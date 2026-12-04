IF DB_ID(N'AmbulanceDispatchDB') IS NULL
    THROW 50000, 'AmbulanceDispatchDB does not exist. Run the base schema first.', 1;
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

IF OBJECT_ID(N'dbo.Users', N'U') IS NULL OR OBJECT_ID(N'dbo.EmergencyLogs', N'U') IS NULL
    THROW 50001, 'Required dispatch tables are missing. Run the base schema first.', 1;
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
        AuditId        int IDENTITY(1,1) NOT NULL CONSTRAINT PK_LoginAuditLogs PRIMARY KEY,
        UserId         int NULL,
        Username       nvarchar(50) NOT NULL,
        DisplayName    nvarchar(100) NULL,
        DispatcherCode nvarchar(30) NULL,
        Role           varchar(20) NOT NULL,
        LoginStatus    varchar(20) NOT NULL,
        LoggedInAt     datetime2(0) NOT NULL CONSTRAINT DF_LoginAuditLogs_LoggedInAt DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT FK_LoginAuditLogs_Users FOREIGN KEY (UserId) REFERENCES dbo.Users(UserId)
    );
END;
GO

IF COL_LENGTH(N'dbo.EmergencyLogs', N'DispatcherCode') IS NULL
    ALTER TABLE dbo.EmergencyLogs ADD DispatcherCode nvarchar(30) NULL;
GO

SET XACT_ABORT ON;
BEGIN TRANSACTION;
DECLARE @NextDispatcherCode int =
    ISNULL((SELECT MAX(TRY_CONVERT(int, SUBSTRING(DispatcherCode, 5, 26)))
            FROM dbo.Users WITH (TABLOCKX, HOLDLOCK)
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
COMMIT TRANSACTION;
GO

IF EXISTS
(
    SELECT DispatcherCode
    FROM dbo.Users
    WHERE DispatcherCode IS NOT NULL
    GROUP BY DispatcherCode
    HAVING COUNT(*) > 1
)
    THROW 50002, 'Duplicate DispatcherCode values exist; resolve them before creating the unique index.', 1;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.Users') AND name=N'UX_Users_DispatcherCode')
    CREATE UNIQUE INDEX UX_Users_DispatcherCode ON dbo.Users(DispatcherCode) WHERE DispatcherCode IS NOT NULL;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.LoginAuditLogs') AND name=N'IX_LoginAuditLogs_LoggedInAt')
    CREATE INDEX IX_LoginAuditLogs_LoggedInAt ON dbo.LoginAuditLogs(LoggedInAt DESC,AuditId DESC);
GO

UPDATE e
SET DispatcherCode = u.DispatcherCode
FROM dbo.EmergencyLogs e
JOIN dbo.Users u ON u.UserId=e.CreatedByUserId
WHERE e.DispatcherCode IS NULL AND u.Role='Dispatcher';
GO
