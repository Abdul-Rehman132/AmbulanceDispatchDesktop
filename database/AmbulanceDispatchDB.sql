IF DB_ID(N'AmbulanceDispatchDB') IS NULL
    EXEC(N'CREATE DATABASE [AmbulanceDispatchDB]');
GO

USE [AmbulanceDispatchDB];
GO

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;
GO

IF OBJECT_ID(N'dbo.Users', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Users
    (
        UserId       int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Users PRIMARY KEY,
        Username     nvarchar(50) NOT NULL,
        PasswordHash nvarchar(100) NOT NULL,
        DisplayName  nvarchar(100) NOT NULL,
        Role         varchar(20) NOT NULL,
        IsActive     bit NOT NULL CONSTRAINT DF_Users_IsActive DEFAULT (1),
        CreatedAt    datetime2(0) NOT NULL CONSTRAINT DF_Users_CreatedAt DEFAULT (SYSUTCDATETIME()),
        DispatcherCode nvarchar(30) NULL,
        Phone        nvarchar(30) NULL,
        BadgeInfo    nvarchar(50) NULL,
        FailedLoginAttempts int NOT NULL CONSTRAINT DF_Users_FailedLoginAttempts DEFAULT (0),
        LockoutUntil datetime2(0) NULL,
        LastFailedLoginAt datetime2(0) NULL,
        CONSTRAINT UQ_Users_Username UNIQUE (Username),
        CONSTRAINT CK_Users_Role CHECK (Role IN ('Admin','Dispatcher'))
    );
END;
GO

IF COL_LENGTH(N'dbo.Users', N'DispatcherCode') IS NULL
    ALTER TABLE dbo.Users ADD DispatcherCode nvarchar(30) NULL;
IF COL_LENGTH(N'dbo.Users', N'Phone') IS NULL
    ALTER TABLE dbo.Users ADD Phone nvarchar(30) NULL;
IF COL_LENGTH(N'dbo.Users', N'BadgeInfo') IS NULL
    ALTER TABLE dbo.Users ADD BadgeInfo nvarchar(50) NULL;
IF COL_LENGTH(N'dbo.Users', N'FailedLoginAttempts') IS NULL
    ALTER TABLE dbo.Users ADD FailedLoginAttempts int NOT NULL CONSTRAINT DF_Users_FailedLoginAttempts DEFAULT (0);
IF COL_LENGTH(N'dbo.Users', N'LockoutUntil') IS NULL
    ALTER TABLE dbo.Users ADD LockoutUntil datetime2(0) NULL;
IF COL_LENGTH(N'dbo.Users', N'LastFailedLoginAt') IS NULL
    ALTER TABLE dbo.Users ADD LastFailedLoginAt datetime2(0) NULL;
GO

IF OBJECT_ID(N'dbo.LoginAuditLogs', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.LoginAuditLogs
    (
        AuditId       int IDENTITY(1,1) NOT NULL CONSTRAINT PK_LoginAuditLogs PRIMARY KEY,
        UserId        int NULL,
        Username      nvarchar(50) NOT NULL,
        DisplayName   nvarchar(100) NULL,
        DispatcherCode nvarchar(30) NULL,
        Role          varchar(20) NOT NULL,
        LoginStatus   varchar(20) NOT NULL,
        LoggedInAt    datetime2(0) NOT NULL CONSTRAINT DF_LoginAuditLogs_LoggedInAt DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT FK_LoginAuditLogs_Users FOREIGN KEY (UserId) REFERENCES dbo.Users(UserId)
    );
END;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.LoginAuditLogs') AND name=N'IX_LoginAuditLogs_LoggedInAt')
    CREATE INDEX IX_LoginAuditLogs_LoggedInAt ON dbo.LoginAuditLogs(LoggedInAt DESC,AuditId DESC);
GO

IF OBJECT_ID(N'dbo.Ambulances', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Ambulances
    (
        AmbulanceId     int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Ambulances PRIMARY KEY,
        UnitCode        nvarchar(20) NOT NULL,
        VehiclePlate    nvarchar(20) NOT NULL,
        CurrentLocation nvarchar(200) NOT NULL,
        Status          varchar(20) NOT NULL CONSTRAINT DF_Ambulances_Status DEFAULT ('Available'),
        CreatedAt       datetime2(0) NOT NULL CONSTRAINT DF_Ambulances_CreatedAt DEFAULT (SYSUTCDATETIME()),
        UpdatedAt       datetime2(0) NOT NULL CONSTRAINT DF_Ambulances_UpdatedAt DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT UQ_Ambulances_UnitCode UNIQUE (UnitCode),
        CONSTRAINT UQ_Ambulances_VehiclePlate UNIQUE (VehiclePlate),
        CONSTRAINT CK_Ambulances_Status CHECK (Status IN ('Available','Maintenance','Offline','Dispatched'))
    );
END;
GO

IF OBJECT_ID(N'dbo.EmergencyLogs', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.EmergencyLogs
    (
        EmergencyLogId   int IDENTITY(1,1) NOT NULL CONSTRAINT PK_EmergencyLogs PRIMARY KEY,
        CallerName       nvarchar(100) NOT NULL,
        CallerPhone      nvarchar(30) NOT NULL,
        Location         nvarchar(250) NOT NULL,
        EmergencyType    nvarchar(100) NOT NULL,
        Severity         varchar(20) NOT NULL,
        Notes            nvarchar(max) NOT NULL CONSTRAINT DF_EmergencyLogs_Notes DEFAULT (N''),
        Status           varchar(20) NOT NULL CONSTRAINT DF_EmergencyLogs_Status DEFAULT ('Waiting'),
        AmbulanceId      int NULL,
        CreatedByUserId  int NOT NULL,
        DispatcherCode   nvarchar(30) NULL,
        DispatchedByUserId int NULL,
        CreatedAt        datetime2(0) NOT NULL CONSTRAINT DF_EmergencyLogs_CreatedAt DEFAULT (SYSUTCDATETIME()),
        DispatchedAt     datetime2(0) NULL,
        OnSceneAt        datetime2(0) NULL,
        EnRouteHospitalAt datetime2(0) NULL,
        ResolvedAt       datetime2(0) NULL,
        CONSTRAINT CK_EmergencyLogs_Severity CHECK (Severity IN ('Critical','Urgent','NonUrgent')),
        CONSTRAINT CK_EmergencyLogs_Status CHECK (Status IN ('Waiting','Dispatched','OnScene','EnRouteHospital','Resolved')),
        CONSTRAINT FK_EmergencyLogs_Ambulances FOREIGN KEY (AmbulanceId) REFERENCES dbo.Ambulances(AmbulanceId),
        CONSTRAINT FK_EmergencyLogs_Users FOREIGN KEY (CreatedByUserId) REFERENCES dbo.Users(UserId),
        CONSTRAINT FK_EmergencyLogs_DispatchedBy FOREIGN KEY (DispatchedByUserId) REFERENCES dbo.Users(UserId),
        CONSTRAINT CK_EmergencyLogs_ResolvedTimestamp CHECK ((Status <> 'Resolved') OR ResolvedAt IS NOT NULL)
    );
END;
GO

IF COL_LENGTH(N'dbo.EmergencyLogs', N'DispatcherCode') IS NULL
    ALTER TABLE dbo.EmergencyLogs ADD DispatcherCode nvarchar(30) NULL;
GO

IF COL_LENGTH(N'dbo.EmergencyLogs', N'DispatchedByUserId') IS NULL
    ALTER TABLE dbo.EmergencyLogs ADD DispatchedByUserId int NULL;
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE parent_object_id=OBJECT_ID(N'dbo.EmergencyLogs') AND name=N'FK_EmergencyLogs_DispatchedBy')
    ALTER TABLE dbo.EmergencyLogs ADD CONSTRAINT FK_EmergencyLogs_DispatchedBy FOREIGN KEY (DispatchedByUserId) REFERENCES dbo.Users(UserId);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.EmergencyLogs') AND name=N'IX_EmergencyLogs_Queue')
    CREATE INDEX IX_EmergencyLogs_Queue ON dbo.EmergencyLogs(Status,Severity,CreatedAt) INCLUDE (EmergencyLogId,Location,EmergencyType);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.EmergencyLogs') AND name=N'IX_EmergencyLogs_CreatedAt')
    CREATE INDEX IX_EmergencyLogs_CreatedAt ON dbo.EmergencyLogs(CreatedAt DESC) INCLUDE (Severity,Status,AmbulanceId);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.EmergencyLogs') AND name=N'IX_EmergencyLogs_Ambulance_Status')
    CREATE INDEX IX_EmergencyLogs_Ambulance_Status ON dbo.EmergencyLogs(AmbulanceId,Status);
GO

/* Seed account passwords: admin=123456, dispatcher=09876. Replace them before production use. */
IF EXISTS (SELECT 1 FROM dbo.Users WHERE Username=N'admin')
    UPDATE dbo.Users
    SET PasswordHash=N'$2a$11$So7EtxHq7ZdiMWovazuxGuB22ABox9raUWm.YVGrCHlWB1/USJwL2',
        DisplayName=N'System Administrator',Role='Admin',IsActive=1
    WHERE Username=N'admin';
ELSE
    INSERT dbo.Users(Username,PasswordHash,DisplayName,Role,IsActive)
    VALUES(N'admin',N'$2a$11$So7EtxHq7ZdiMWovazuxGuB22ABox9raUWm.YVGrCHlWB1/USJwL2',N'System Administrator','Admin',1);

IF EXISTS (SELECT 1 FROM dbo.Users WHERE Username=N'dispatcher')
    UPDATE dbo.Users
    SET PasswordHash=N'$2a$11$bI5BlKsLJinLGPk/I97ScOsX3GLHp3fExFBM5EOHj8ZnmW/iVVlVq',
        DisplayName=N'Demo Dispatcher',Role='Dispatcher',IsActive=1
    WHERE Username=N'dispatcher';
ELSE
    INSERT dbo.Users(Username,PasswordHash,DisplayName,Role,IsActive)
    VALUES(N'dispatcher',N'$2a$11$bI5BlKsLJinLGPk/I97ScOsX3GLHp3fExFBM5EOHj8ZnmW/iVVlVq',N'Demo Dispatcher','Dispatcher',1);
GO

DECLARE @NextDispatcherCode int =
    ISNULL((SELECT MAX(TRY_CONVERT(int, SUBSTRING(DispatcherCode, 5, 26)))
            FROM dbo.Users
            WHERE Role='Dispatcher' AND DispatcherCode LIKE N'DSP-%'), 1000) + 1;
;WITH MissingDispatcherCodes AS
(
    SELECT UserId, ROW_NUMBER() OVER (ORDER BY UserId) AS RowNum
    FROM dbo.Users
    WHERE Role='Dispatcher' AND DispatcherCode IS NULL
)
UPDATE u
SET DispatcherCode = CONCAT(N'DSP-', @NextDispatcherCode + missing.RowNum - 1)
FROM dbo.Users u
JOIN MissingDispatcherCodes missing ON missing.UserId=u.UserId;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.Users') AND name=N'UX_Users_DispatcherCode')
    CREATE UNIQUE INDEX UX_Users_DispatcherCode ON dbo.Users(DispatcherCode) WHERE DispatcherCode IS NOT NULL;
GO

IF NOT EXISTS (SELECT 1 FROM dbo.Ambulances WHERE UnitCode=N'AMB-101')
    INSERT dbo.Ambulances(UnitCode,VehiclePlate,CurrentLocation,Status) VALUES(N'AMB-101',N'EMS-101',N'Central Station','Available');
IF NOT EXISTS (SELECT 1 FROM dbo.Ambulances WHERE UnitCode=N'AMB-102')
    INSERT dbo.Ambulances(UnitCode,VehiclePlate,CurrentLocation,Status) VALUES(N'AMB-102',N'EMS-102',N'North Station','Available');
IF NOT EXISTS (SELECT 1 FROM dbo.Ambulances WHERE UnitCode=N'AMB-103')
    INSERT dbo.Ambulances(UnitCode,VehiclePlate,CurrentLocation,Status) VALUES(N'AMB-103',N'EMS-103',N'South Station','Maintenance');
GO

DECLARE @AdminId int=(SELECT UserId FROM dbo.Users WHERE Username=N'admin');
DECLARE @DispatcherId int=(SELECT UserId FROM dbo.Users WHERE Username=N'dispatcher');
DECLARE @Unit101 int=(SELECT AmbulanceId FROM dbo.Ambulances WHERE UnitCode=N'AMB-101');
DECLARE @Unit102 int=(SELECT AmbulanceId FROM dbo.Ambulances WHERE UnitCode=N'AMB-102');

IF NOT EXISTS (SELECT 1 FROM dbo.EmergencyLogs)
BEGIN
    INSERT dbo.EmergencyLogs
        (CallerName,CallerPhone,Location,EmergencyType,Severity,Notes,Status,AmbulanceId,CreatedByUserId,CreatedAt,DispatchedAt,OnSceneAt)
    VALUES
        (N'Jordan Lee',N'555-0101',N'100 Main Street',N'Medical emergency','Critical',N'Chest pain; caller conscious','OnScene',@Unit101,@DispatcherId,DATEADD(MINUTE,-28,SYSUTCDATETIME()),DATEADD(MINUTE,-22,SYSUTCDATETIME()),DATEADD(MINUTE,-8,SYSUTCDATETIME())),
        (N'Casey Morgan',N'555-0102',N'42 North Avenue',N'Traffic collision','Urgent',N'Two vehicles; injuries reported','Dispatched',@Unit102,@DispatcherId,DATEADD(MINUTE,-12,SYSUTCDATETIME()),DATEADD(MINUTE,-6,SYSUTCDATETIME()),NULL),
        (N'Taylor Reed',N'555-0103',N'8 Garden Road',N'Fall injury','NonUrgent',N'Caller requests assistance','Waiting',NULL,@DispatcherId,DATEADD(MINUTE,-3,SYSUTCDATETIME()),NULL,NULL);
    UPDATE dbo.Ambulances SET Status='Dispatched' WHERE AmbulanceId IN (@Unit101,@Unit102);
END;
GO

UPDATE e
SET DispatcherCode = u.DispatcherCode
FROM dbo.EmergencyLogs e
JOIN dbo.Users u ON u.UserId=e.CreatedByUserId
WHERE e.DispatcherCode IS NULL AND u.Role='Dispatcher';
GO
