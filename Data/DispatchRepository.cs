using System.Data;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace AmbulanceDispatchDesktop.Data;

public sealed class DispatchRepository
{
    private const int LoginFailureLimit = 5;
    private const int LoginLockoutMinutes = 15;
    private readonly string _connectionString;
    public DispatchRepository(string connectionString) => _connectionString = connectionString;

    private SqlConnection CreateConnection() => new(_connectionString);

    public async Task<DispatchUser?> LoginAsync(string username, string password)
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        try
        {
            var normalizedUsername = username.Trim();
            if (normalizedUsername.Length > 50)
            {
                await InsertLoginAuditAsync(connection, transaction, null, normalizedUsername[..50], null, null, "Unknown", "Failed");
                await transaction.CommitAsync();
                return null;
            }

            int userId = 0;
            string storedUsername = normalizedUsername;
            string displayName = "";
            string roleText = "Unknown";
            string hash = "";
            string? dispatcherCode = null;
            string? phone = null;
            string? badgeInfo = null;
            bool isActive = false;
            int failedAttempts = 0;
            DateTime? lockoutUntil = null;
            DateTime? lastFailedAt = null;
            var found = false;

            await using (var command = new SqlCommand("""
                SELECT UserId,Username,DisplayName,Role,PasswordHash,IsActive,DispatcherCode,Phone,BadgeInfo,FailedLoginAttempts,LockoutUntil,LastFailedLoginAt
                FROM dbo.Users WITH (UPDLOCK, ROWLOCK)
                WHERE Username=@username
                """, connection, transaction))
            {
                command.Parameters.Add("@username", SqlDbType.NVarChar, 50).Value = normalizedUsername;
                await using var reader = await command.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                {
                    found = true;
                    userId = reader.GetInt32(0);
                    storedUsername = reader.GetString(1);
                    displayName = reader.GetString(2);
                    roleText = reader.GetString(3);
                    hash = reader.GetString(4);
                    isActive = reader.GetBoolean(5);
                    dispatcherCode = reader.IsDBNull(6) ? null : reader.GetString(6);
                    phone = reader.IsDBNull(7) ? null : reader.GetString(7);
                    badgeInfo = reader.IsDBNull(8) ? null : reader.GetString(8);
                    failedAttempts = reader.GetInt32(9);
                    lockoutUntil = reader.IsDBNull(10) ? null : reader.GetDateTime(10);
                    lastFailedAt = reader.IsDBNull(11) ? null : reader.GetDateTime(11);
                }
            }

            if (!found)
            {
                await InsertLoginAuditAsync(connection, transaction, null, normalizedUsername, null, null, "Unknown", "Failed");
                await transaction.CommitAsync();
                return null;
            }

            var roleLabel = Enum.TryParse<UserRole>(roleText, true, out var role) ? role.ToString() : "Unknown";
            if (lockoutUntil > DateTime.UtcNow)
            {
                await InsertLoginAuditAsync(connection, transaction, userId, storedUsername, displayName, dispatcherCode, roleLabel, "Locked");
                await transaction.CommitAsync();
                return null;
            }

            var passwordMatches = isActive && BCrypt.Net.BCrypt.Verify(password, hash);
            if (!passwordMatches || roleLabel == "Unknown")
            {
                if ((lockoutUntil.HasValue && lockoutUntil.Value <= DateTime.UtcNow) ||
                    (lastFailedAt.HasValue && lastFailedAt.Value <= DateTime.UtcNow.AddMinutes(-LoginLockoutMinutes)))
                    failedAttempts = 0;
                failedAttempts++;
                await using var updateFailure = new SqlCommand("""
                    UPDATE dbo.Users
                    SET FailedLoginAttempts=@failedAttempts,
                        LastFailedLoginAt=SYSUTCDATETIME(),
                        LockoutUntil=CASE WHEN @failedAttempts>=@failureLimit THEN DATEADD(MINUTE,@lockoutMinutes,SYSUTCDATETIME()) ELSE NULL END
                    WHERE UserId=@userId
                    """, connection, transaction);
                updateFailure.Parameters.Add("@failedAttempts", SqlDbType.Int).Value = failedAttempts;
                updateFailure.Parameters.Add("@failureLimit", SqlDbType.Int).Value = LoginFailureLimit;
                updateFailure.Parameters.Add("@lockoutMinutes", SqlDbType.Int).Value = LoginLockoutMinutes;
                updateFailure.Parameters.Add("@userId", SqlDbType.Int).Value = userId;
                await updateFailure.ExecuteNonQueryAsync();
                await InsertLoginAuditAsync(connection, transaction, userId, storedUsername, displayName, dispatcherCode, roleLabel, "Failed");
                await transaction.CommitAsync();
                return null;
            }

            if (role == UserRole.Dispatcher && string.IsNullOrWhiteSpace(dispatcherCode))
            {
                dispatcherCode = await AllocateDispatcherCodeAsync(connection, transaction);
                await using var assignCode = new SqlCommand("UPDATE dbo.Users SET DispatcherCode=@code WHERE UserId=@userId", connection, transaction);
                assignCode.Parameters.Add("@code", SqlDbType.NVarChar, 30).Value = dispatcherCode;
                assignCode.Parameters.Add("@userId", SqlDbType.Int).Value = userId;
                await assignCode.ExecuteNonQueryAsync();
            }

            await using (var resetFailures = new SqlCommand("UPDATE dbo.Users SET FailedLoginAttempts=0,LockoutUntil=NULL,LastFailedLoginAt=NULL WHERE UserId=@userId", connection, transaction))
            {
                resetFailures.Parameters.Add("@userId", SqlDbType.Int).Value = userId;
                await resetFailures.ExecuteNonQueryAsync();
            }
            await InsertLoginAuditAsync(connection, transaction, userId, storedUsername, displayName, dispatcherCode, roleLabel, "Success");
            await transaction.CommitAsync();
            return new DispatchUser(userId, storedUsername, displayName, role, dispatcherCode, phone, badgeInfo);
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<DashboardStats> GetDashboardStatsAsync()
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync();
        const string sql = """
            SELECT
              (SELECT COUNT(*) FROM dbo.EmergencyLogs WHERE Status IN ('Dispatched','OnScene','EnRouteHospital')) ActiveCount,
              (SELECT COUNT(*) FROM dbo.Ambulances WHERE Status='Available') AvailableCount,
              (SELECT COUNT(*) FROM dbo.EmergencyLogs WHERE Status='Waiting') QueueCount,
              (SELECT AVG(CAST(DATEDIFF(SECOND,CreatedAt,DispatchedAt) AS float)/60.0) FROM dbo.EmergencyLogs WHERE DispatchedAt IS NOT NULL) AvgResponse
            """;
        await using var cmd = new SqlCommand(sql, connection);
        await using var reader = await cmd.ExecuteReaderAsync();
        await reader.ReadAsync();
        return new DashboardStats(reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2), reader.IsDBNull(3) ? null : reader.GetDouble(3));
    }

    public async Task<int> CreateEmergencyAsync(string caller, string phone, string location, string type, EmergencySeverity severity, string notes, DispatchUser dispatcher)
    {
        if (dispatcher.Role != UserRole.Dispatcher || !IsDispatcherCode(dispatcher.DispatcherCode))
            throw new InvalidOperationException("An authenticated Dispatcher with a valid Dispatcher ID is required to create an emergency call.");
        const string sql = """
            INSERT dbo.EmergencyLogs (CallerName,CallerPhone,Location,EmergencyType,Severity,Notes,Status,CreatedByUserId,DispatcherCode)
            OUTPUT INSERTED.EmergencyLogId
            SELECT @caller,@phone,@location,@type,@severity,@notes,'Waiting',u.UserId,u.DispatcherCode
            FROM dbo.Users u
            WHERE u.UserId=@userId AND u.Role='Dispatcher' AND u.IsActive=1 AND u.DispatcherCode=@dispatcherCode
            """;
        await using var connection = CreateConnection();
        await connection.OpenAsync();
        await using var cmd = new SqlCommand(sql, connection);
        AddEmergencyParameters(cmd, caller, phone, location, type, severity, notes, dispatcher.UserId);
        cmd.Parameters.Add("@dispatcherCode", SqlDbType.NVarChar, 30).Value = dispatcher.DispatcherCode!;
        var result = await cmd.ExecuteScalarAsync();
        return result is null
            ? throw new InvalidOperationException("The Dispatcher account is inactive or its Dispatcher ID is no longer valid.")
            : Convert.ToInt32(result);
    }

    public async Task<List<EmergencyLog>> GetWaitingEmergenciesAsync()
    {
        const string sql = """
            SELECT e.EmergencyLogId,e.CallerName,e.CallerPhone,e.Location,e.EmergencyType,e.Severity,e.Notes,e.Status,e.AmbulanceId,a.UnitCode,e.CreatedAt,e.DispatchedAt,e.OnSceneAt,e.EnRouteHospitalAt,e.ResolvedAt,u.DisplayName,e.DispatcherCode
            FROM dbo.EmergencyLogs e LEFT JOIN dbo.Ambulances a ON a.AmbulanceId=e.AmbulanceId
            LEFT JOIN dbo.Users u ON u.UserId=e.CreatedByUserId WHERE e.Status='Waiting'
            ORDER BY CASE e.Severity WHEN 'Critical' THEN 0 WHEN 'Urgent' THEN 1 ELSE 2 END,e.CreatedAt,e.EmergencyLogId
            """;
        return await QueryLogsAsync(sql);
    }

    public async Task<List<Ambulance>> GetAmbulancesAsync(DispatchUser actor)
    {
        EnsureAdminActor(actor);
        const string sql = "SELECT AmbulanceId,UnitCode,VehiclePlate,CurrentLocation,Status FROM dbo.Ambulances ORDER BY UnitCode";
        var results = new List<Ambulance>();
        await using var connection = CreateConnection();
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        try
        {
            await EnsureAdminAsync(connection, transaction, actor);
            await using var cmd = new SqlCommand(sql, connection, transaction);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                results.Add(new Ambulance(reader.GetInt32(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), Enum.Parse<AmbulanceStatus>(reader.GetString(4), true)));
            await reader.CloseAsync();
            await transaction.CommitAsync();
            return results;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<int> DispatchNextAsync(int userId)
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            const string ambulanceSql = "SELECT TOP(1) AmbulanceId FROM dbo.Ambulances WITH (UPDLOCK,ROWLOCK) WHERE Status='Available' ORDER BY AmbulanceId";
            await using var ambulanceCmd = new SqlCommand(ambulanceSql, connection, transaction);
            var ambulanceValue = await ambulanceCmd.ExecuteScalarAsync();
            if (ambulanceValue is null) { await transaction.RollbackAsync(); return 0; }

            const string emergencySql = """
                SELECT TOP(1) EmergencyLogId FROM dbo.EmergencyLogs WITH (UPDLOCK,ROWLOCK)
                WHERE Status='Waiting'
                ORDER BY CASE Severity WHEN 'Critical' THEN 0 WHEN 'Urgent' THEN 1 ELSE 2 END,CreatedAt,EmergencyLogId
                """;
            await using var emergencyCmd = new SqlCommand(emergencySql, connection, transaction);
            var emergencyValue = await emergencyCmd.ExecuteScalarAsync();
            if (emergencyValue is null) { await transaction.RollbackAsync(); return 0; }
            await using var update = new SqlCommand("""
                UPDATE dbo.EmergencyLogs SET AmbulanceId=@ambulance,Status='Dispatched',DispatchedAt=SYSUTCDATETIME(),DispatchedByUserId=@user
                WHERE EmergencyLogId=@emergency AND Status='Waiting';
                UPDATE dbo.Ambulances SET Status='Dispatched',UpdatedAt=SYSUTCDATETIME() WHERE AmbulanceId=@ambulance AND Status='Available';
                """, connection, transaction);
            update.Parameters.Add("@ambulance", SqlDbType.Int).Value = Convert.ToInt32(ambulanceValue);
            update.Parameters.Add("@emergency", SqlDbType.Int).Value = Convert.ToInt32(emergencyValue);
            update.Parameters.Add("@user", SqlDbType.Int).Value = userId;
            if (await update.ExecuteNonQueryAsync() != 2) throw new DBConcurrencyException("Dispatch assignment changed while being processed.");
            await transaction.CommitAsync();
            return Convert.ToInt32(emergencyValue);
        }
        catch { await transaction.RollbackAsync(); throw; }
    }

    public async Task<List<EmergencyLog>> GetActiveEmergenciesAsync() =>
        await QueryLogsAsync("""
            SELECT e.EmergencyLogId,e.CallerName,e.CallerPhone,e.Location,e.EmergencyType,e.Severity,e.Notes,e.Status,e.AmbulanceId,a.UnitCode,e.CreatedAt,e.DispatchedAt,e.OnSceneAt,e.EnRouteHospitalAt,e.ResolvedAt,u.DisplayName,e.DispatcherCode
            FROM dbo.EmergencyLogs e LEFT JOIN dbo.Ambulances a ON a.AmbulanceId=e.AmbulanceId
            LEFT JOIN dbo.Users u ON u.UserId=e.CreatedByUserId WHERE e.Status IN ('Dispatched','OnScene','EnRouteHospital')
            ORDER BY e.CreatedAt
            """);

    public async Task AdvanceStageAsync(int emergencyId)
    {
        const string sql = """
            UPDATE dbo.EmergencyLogs SET
              Status=CASE Status WHEN 'Dispatched' THEN 'OnScene' WHEN 'OnScene' THEN 'EnRouteHospital' ELSE Status END,
              OnSceneAt=CASE WHEN Status='Dispatched' THEN SYSUTCDATETIME() ELSE OnSceneAt END,
              EnRouteHospitalAt=CASE WHEN Status='OnScene' THEN SYSUTCDATETIME() ELSE EnRouteHospitalAt END
            WHERE EmergencyLogId=@id AND Status IN ('Dispatched','OnScene')
            """;
        await using var connection = CreateConnection();
        await connection.OpenAsync();
        await using var cmd = new SqlCommand(sql, connection);
        cmd.Parameters.Add("@id", SqlDbType.Int).Value = emergencyId;
        if (await cmd.ExecuteNonQueryAsync() != 1) throw new InvalidOperationException("This dispatch cannot advance; refresh the active missions.");
    }

    public async Task CloseEmergencyAsync(int emergencyId)
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            await using var cmd = new SqlCommand("""
                DECLARE @AmbulanceId int;
                SELECT @AmbulanceId=AmbulanceId FROM dbo.EmergencyLogs WITH (UPDLOCK,ROWLOCK)
                WHERE EmergencyLogId=@id AND Status IN ('Dispatched','OnScene','EnRouteHospital');
                IF @AmbulanceId IS NULL THROW 50001,'Active emergency not found.',1;
                UPDATE dbo.EmergencyLogs SET Status='Resolved',ResolvedAt=SYSUTCDATETIME() WHERE EmergencyLogId=@id;
                UPDATE dbo.Ambulances SET Status='Available',UpdatedAt=SYSUTCDATETIME() WHERE AmbulanceId=@AmbulanceId;
                """, connection, transaction);
            cmd.Parameters.Add("@id", SqlDbType.Int).Value = emergencyId;
            await cmd.ExecuteNonQueryAsync();
            await transaction.CommitAsync();
        }
        catch { await transaction.RollbackAsync(); throw; }
    }

    public async Task AddAmbulanceAsync(DispatchUser actor, string unitCode, string plate, string location)
    {
        EnsureAdminActor(actor);
        await using var connection = CreateConnection();
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        try
        {
            await EnsureAdminAsync(connection, transaction, actor);
            await using var cmd = new SqlCommand("INSERT dbo.Ambulances(UnitCode,VehiclePlate,CurrentLocation,Status) VALUES(@unit,@plate,@location,'Available')", connection, transaction);
            cmd.Parameters.Add("@unit", SqlDbType.NVarChar, 20).Value = unitCode.Trim();
            cmd.Parameters.Add("@plate", SqlDbType.NVarChar, 20).Value = plate.Trim();
            cmd.Parameters.Add("@location", SqlDbType.NVarChar, 200).Value = location.Trim();
            await cmd.ExecuteNonQueryAsync();
            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task SetAmbulanceStatusAsync(DispatchUser actor, int id, AmbulanceStatus status)
    {
        EnsureAdminActor(actor);
        await using var connection = CreateConnection();
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        try
        {
            await EnsureAdminAsync(connection, transaction, actor);
            await using var cmd = new SqlCommand("UPDATE dbo.Ambulances SET Status=@status,UpdatedAt=SYSUTCDATETIME() WHERE AmbulanceId=@id AND Status<>'Dispatched'", connection, transaction);
            cmd.Parameters.Add("@status", SqlDbType.VarChar, 20).Value = status.ToString();
            cmd.Parameters.Add("@id", SqlDbType.Int).Value = id;
            if (await cmd.ExecuteNonQueryAsync() != 1) throw new InvalidOperationException("Ambulance status was not changed; dispatched units cannot be toggled.");
            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<DispatchUser> RegisterDispatcherAsync(string username, string displayName, string password, string? phone, string? badgeInfo)
    {
        ValidateNewAccount(username, displayName);
        PasswordPolicy.Validate(password);
        if (phone?.Length > 30) throw new InvalidOperationException("Phone number must be 30 characters or fewer.");
        if (badgeInfo?.Length > 50) throw new InvalidOperationException("Badge information must be 50 characters or fewer.");

        await using var connection = CreateConnection();
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        try
        {
            var dispatcherCode = await AllocateDispatcherCodeAsync(connection, transaction);
            await using var cmd = new SqlCommand("""
                INSERT dbo.Users(Username,PasswordHash,DisplayName,Role,IsActive,DispatcherCode,Phone,BadgeInfo)
                OUTPUT INSERTED.UserId
                VALUES(@username,@hash,@display,'Dispatcher',1,@dispatcherCode,@phone,@badgeInfo)
                """, connection, transaction);
            cmd.Parameters.Add("@username", SqlDbType.NVarChar, 50).Value = username.Trim();
            cmd.Parameters.Add("@hash", SqlDbType.NVarChar, 100).Value = BCrypt.Net.BCrypt.HashPassword(password);
            cmd.Parameters.Add("@display", SqlDbType.NVarChar, 100).Value = displayName.Trim();
            cmd.Parameters.Add("@dispatcherCode", SqlDbType.NVarChar, 30).Value = dispatcherCode;
            cmd.Parameters.Add("@phone", SqlDbType.NVarChar, 30).Value = (object?)phone?.Trim() ?? DBNull.Value;
            cmd.Parameters.Add("@badgeInfo", SqlDbType.NVarChar, 50).Value = (object?)badgeInfo?.Trim() ?? DBNull.Value;
            var userId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            await InsertLoginAuditAsync(connection, transaction, userId, username.Trim(), displayName.Trim(), dispatcherCode, UserRole.Dispatcher.ToString(), "Success");
            await transaction.CommitAsync();
            return new DispatchUser(userId, username.Trim(), displayName.Trim(), UserRole.Dispatcher, dispatcherCode, phone?.Trim(), badgeInfo?.Trim());
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task CreateUserAsync(DispatchUser actor, string username, string displayName, string password, UserRole role)
    {
        EnsureAdminActor(actor);
        ValidateNewAccount(username, displayName);
        PasswordPolicy.Validate(password);

        await using var connection = CreateConnection();
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        try
        {
            await EnsureAdminAsync(connection, transaction, actor);
            var dispatcherCode = role == UserRole.Dispatcher ? await AllocateDispatcherCodeAsync(connection, transaction) : null;
            await using var cmd = new SqlCommand("""
                INSERT dbo.Users(Username,PasswordHash,DisplayName,Role,IsActive,DispatcherCode)
                VALUES(@username,@hash,@display,@role,1,@dispatcherCode)
                """, connection, transaction);
            cmd.Parameters.Add("@username", SqlDbType.NVarChar, 50).Value = username.Trim();
            cmd.Parameters.Add("@hash", SqlDbType.NVarChar, 100).Value = BCrypt.Net.BCrypt.HashPassword(password);
            cmd.Parameters.Add("@display", SqlDbType.NVarChar, 100).Value = displayName.Trim();
            cmd.Parameters.Add("@role", SqlDbType.VarChar, 20).Value = role.ToString();
            cmd.Parameters.Add("@dispatcherCode", SqlDbType.NVarChar, 30).Value = (object?)dispatcherCode ?? DBNull.Value;
            await cmd.ExecuteNonQueryAsync();
            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<List<ManagedUser>> GetUsersAsync(DispatchUser actor)
    {
        EnsureAdminActor(actor);
        var users = new List<ManagedUser>();
        await using var connection = CreateConnection();
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        try
        {
            await EnsureAdminAsync(connection, transaction, actor);
            await using var cmd = new SqlCommand("SELECT UserId,Username,DisplayName,Role,IsActive FROM dbo.Users ORDER BY Username", connection, transaction);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                users.Add(new ManagedUser(reader.GetInt32(0), reader.GetString(1), reader.GetString(2), Enum.Parse<UserRole>(reader.GetString(3), true), reader.GetBoolean(4)));
            await reader.CloseAsync();
            await transaction.CommitAsync();
            return users;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task SetUserActiveAsync(DispatchUser actor, int userId, bool isActive)
    {
        EnsureAdminActor(actor);
        if (userId == actor.UserId && !isActive) throw new InvalidOperationException("You cannot deactivate the account currently signed in.");
        await using var connection = CreateConnection();
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        try
        {
            await EnsureAdminAsync(connection, transaction, actor);
            await using var cmd = new SqlCommand("UPDATE dbo.Users SET IsActive=@active WHERE UserId=@id", connection, transaction);
            cmd.Parameters.Add("@active", SqlDbType.Bit).Value = isActive;
            cmd.Parameters.Add("@id", SqlDbType.Int).Value = userId;
            if (await cmd.ExecuteNonQueryAsync() != 1) throw new InvalidOperationException("User account not found.");
            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<List<DispatcherAccount>> GetDispatcherAccountsAsync(DispatchUser actor)
    {
        EnsureAdminActor(actor);
        var dispatchers = new List<DispatcherAccount>();
        await using var connection = CreateConnection();
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        try
        {
            await EnsureAdminAsync(connection, transaction, actor);
            await using var cmd = new SqlCommand("""
                SELECT UserId,Username,DisplayName,DispatcherCode,Phone,BadgeInfo,CreatedAt,IsActive
                FROM dbo.Users WHERE Role='Dispatcher' ORDER BY CreatedAt DESC
                """, connection, transaction);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                dispatchers.Add(new DispatcherAccount(
                    reader.GetInt32(0), reader.GetString(1), reader.GetString(2),
                    reader.IsDBNull(3) ? null : reader.GetString(3),
                    reader.IsDBNull(4) ? null : reader.GetString(4),
                    reader.IsDBNull(5) ? null : reader.GetString(5),
                    reader.GetDateTime(6), reader.GetBoolean(7)));
            }
            await reader.CloseAsync();
            await transaction.CommitAsync();
            return dispatchers;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<List<LoginAuditEntry>> GetLoginAuditLogsAsync(DispatchUser actor)
    {
        EnsureAdminActor(actor);
        var auditEntries = new List<LoginAuditEntry>();
        await using var connection = CreateConnection();
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        try
        {
            await EnsureAdminAsync(connection, transaction, actor);
            await using var cmd = new SqlCommand("""
                SELECT TOP(1000) AuditId,UserId,Username,DisplayName,DispatcherCode,Role,LoginStatus,LoggedInAt
                FROM dbo.LoginAuditLogs ORDER BY LoggedInAt DESC,AuditId DESC
                """, connection, transaction);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                auditEntries.Add(new LoginAuditEntry(
                    reader.GetInt32(0), reader.IsDBNull(1) ? null : reader.GetInt32(1),
                    reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetString(3),
                    reader.IsDBNull(4) ? null : reader.GetString(4), reader.GetString(5),
                    reader.GetString(6), reader.GetDateTime(7)));
            }
            await reader.CloseAsync();
            await transaction.CommitAsync();
            return auditEntries;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<List<EmergencyLog>> SearchLogsAsync(LogFilter filter)
    {
        const string sql = """
            SELECT e.EmergencyLogId,e.CallerName,e.CallerPhone,e.Location,e.EmergencyType,e.Severity,e.Notes,e.Status,e.AmbulanceId,a.UnitCode,e.CreatedAt,e.DispatchedAt,e.OnSceneAt,e.EnRouteHospitalAt,e.ResolvedAt,u.DisplayName,e.DispatcherCode
            FROM dbo.EmergencyLogs e LEFT JOIN dbo.Ambulances a ON a.AmbulanceId=e.AmbulanceId
            LEFT JOIN dbo.Users u ON u.UserId=e.CreatedByUserId
            WHERE (@from IS NULL OR e.CreatedAt>=@from) AND (@to IS NULL OR e.CreatedAt<DATEADD(day,1,@to))
              AND (@severity IS NULL OR e.Severity=@severity) AND (@status IS NULL OR e.Status=@status)
              AND (@unit IS NULL OR a.UnitCode=@unit)
              AND (@keyword IS NULL OR e.CallerName LIKE @like OR e.CallerPhone LIKE @like OR e.Location LIKE @like OR e.EmergencyType LIKE @like OR e.Notes LIKE @like)
            ORDER BY e.CreatedAt DESC
            """;
        await using var connection = CreateConnection();
        await connection.OpenAsync();
        await using var cmd = new SqlCommand(sql, connection);
        cmd.Parameters.Add("@from", SqlDbType.DateTime2).Value = (object?)filter.From ?? DBNull.Value;
        cmd.Parameters.Add("@to", SqlDbType.DateTime2).Value = (object?)filter.To ?? DBNull.Value;
        cmd.Parameters.Add("@severity", SqlDbType.VarChar, 20).Value = (object?)filter.Severity?.ToString() ?? DBNull.Value;
        cmd.Parameters.Add("@status", SqlDbType.VarChar, 20).Value = (object?)filter.Status?.ToString() ?? DBNull.Value;
        cmd.Parameters.Add("@unit", SqlDbType.NVarChar, 20).Value = string.IsNullOrWhiteSpace(filter.UnitCode) ? DBNull.Value : filter.UnitCode;
        cmd.Parameters.Add("@keyword", SqlDbType.NVarChar, 200).Value = string.IsNullOrWhiteSpace(filter.Keyword) ? DBNull.Value : filter.Keyword;
        cmd.Parameters.Add("@like", SqlDbType.NVarChar, 402).Value = "%" + (filter.Keyword ?? "") + "%";
        return await ReadLogsAsync(cmd);
    }

    public async Task<AnalyticsSummary> GetAnalyticsAsync(DispatchUser actor)
    {
        EnsureAdminActor(actor);
        const string sql = """
            SELECT AVG(CASE WHEN DispatchedAt IS NOT NULL THEN CAST(DATEDIFF(SECOND,CreatedAt,DispatchedAt) AS float)/60.0 END),
              SUM(CASE WHEN Severity='Critical' THEN 1 ELSE 0 END),SUM(CASE WHEN Severity='Urgent' THEN 1 ELSE 0 END),
              SUM(CASE WHEN Severity='NonUrgent' THEN 1 ELSE 0 END) FROM dbo.EmergencyLogs
            """;
        await using var connection = CreateConnection();
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        try
        {
            await EnsureAdminAsync(connection, transaction, actor);
            await using var cmd = new SqlCommand(sql, connection, transaction);
            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();
            var result = new AnalyticsSummary(reader.IsDBNull(0) ? null : reader.GetDouble(0), reader.IsDBNull(1) ? 0 : reader.GetInt32(1), reader.IsDBNull(2) ? 0 : reader.GetInt32(2), reader.IsDBNull(3) ? 0 : reader.GetInt32(3));
            await reader.CloseAsync();
            await transaction.CommitAsync();
            return result;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<List<EmergencyLog>> GetAllLogsForAdminAsync(DispatchUser actor)
    {
        EnsureAdminActor(actor);
        const string sql = """
            SELECT e.EmergencyLogId,e.CallerName,e.CallerPhone,e.Location,e.EmergencyType,e.Severity,e.Notes,e.Status,e.AmbulanceId,a.UnitCode,e.CreatedAt,e.DispatchedAt,e.OnSceneAt,e.EnRouteHospitalAt,e.ResolvedAt,u.DisplayName,e.DispatcherCode
            FROM dbo.EmergencyLogs e LEFT JOIN dbo.Ambulances a ON a.AmbulanceId=e.AmbulanceId
            LEFT JOIN dbo.Users u ON u.UserId=e.CreatedByUserId
            ORDER BY e.CreatedAt DESC
            """;
        await using var connection = CreateConnection();
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        try
        {
            await EnsureAdminAsync(connection, transaction, actor);
            await using var cmd = new SqlCommand(sql, connection, transaction);
            var logs = await ReadLogsAsync(cmd);
            await transaction.CommitAsync();
            return logs;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<bool> HealthCheckAsync()
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync();
        await using var cmd = new SqlCommand("SELECT 1", connection);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync()) == 1;
    }

    public async Task SeedSampleDataAsync(DispatchUser actor)
    {
        EnsureAdminActor(actor);
        await using var connection = CreateConnection();
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        try
        {
            await EnsureAdminAsync(connection, transaction, actor);
            const string sql = """
                IF EXISTS(SELECT 1 FROM dbo.Users WHERE Username='admin')
                  UPDATE dbo.Users SET PasswordHash=@adminHash,DisplayName='System Administrator',Role='Admin',IsActive=1 WHERE Username='admin';
                ELSE
                  INSERT dbo.Users(Username,PasswordHash,DisplayName,Role,IsActive) VALUES('admin',@adminHash,'System Administrator','Admin',1);
                IF EXISTS(SELECT 1 FROM dbo.Users WHERE Username='dispatcher')
                  UPDATE dbo.Users SET PasswordHash=@dispatcherHash,DisplayName='Demo Dispatcher',Role='Dispatcher',IsActive=1 WHERE Username='dispatcher';
                ELSE
                  INSERT dbo.Users(Username,PasswordHash,DisplayName,Role,IsActive) VALUES('dispatcher',@dispatcherHash,'Demo Dispatcher','Dispatcher',1);
                IF NOT EXISTS(SELECT 1 FROM dbo.Ambulances)
                BEGIN
                  INSERT dbo.Ambulances(UnitCode,VehiclePlate,CurrentLocation,Status) VALUES
                    ('AMB-101','EMS-101','Central Station','Available'),('AMB-102','EMS-102','North Station','Available'),
                    ('AMB-103','EMS-103','South Station','Maintenance');
                END
                """;
            await using var cmd = new SqlCommand(sql, connection, transaction);
            cmd.Parameters.Add("@adminHash", SqlDbType.NVarChar, 100).Value = BCrypt.Net.BCrypt.HashPassword("123456");
            cmd.Parameters.Add("@dispatcherHash", SqlDbType.NVarChar, 100).Value = BCrypt.Net.BCrypt.HashPassword("09876");
            await cmd.ExecuteNonQueryAsync();
            await transaction.CommitAsync();
        }
        catch { await transaction.RollbackAsync(); throw; }
    }

    private static void ValidateNewAccount(string username, string displayName)
    {
        if (!Regex.IsMatch(username.Trim(), @"^[A-Za-z0-9._-]{3,50}$", RegexOptions.CultureInvariant))
            throw new InvalidOperationException("Username must be 3-50 characters and contain only letters, numbers, dots, underscores, or hyphens.");
        if (string.IsNullOrWhiteSpace(displayName) || displayName.Trim().Length > 100)
            throw new InvalidOperationException("Display name is required and must be 100 characters or fewer.");
    }

    private static bool IsDispatcherCode(string? code) =>
        code is not null && Regex.IsMatch(code, @"^DSP-[0-9]+$", RegexOptions.CultureInvariant);

    private static void EnsureAdminActor(DispatchUser actor)
    {
        if (actor.Role != UserRole.Admin)
            throw new UnauthorizedAccessException("This operation requires an authenticated Admin account.");
    }

    private static async Task EnsureAdminAsync(SqlConnection connection, SqlTransaction transaction, DispatchUser actor)
    {
        await using var cmd = new SqlCommand("""
            SELECT 1 FROM dbo.Users WITH (UPDLOCK,HOLDLOCK)
            WHERE UserId=@userId AND Role='Admin' AND IsActive=1
            """, connection, transaction);
        cmd.Parameters.Add("@userId", SqlDbType.Int).Value = actor.UserId;
        if (await cmd.ExecuteScalarAsync() is null)
            throw new UnauthorizedAccessException("The authenticated Admin account is inactive or no longer has Admin privileges.");
    }

    private static async Task<string> AllocateDispatcherCodeAsync(SqlConnection connection, SqlTransaction transaction)
    {
        await using (var appLock = new SqlCommand("""
            DECLARE @result int;
            EXEC @result = sys.sp_getapplock
                @Resource=N'DispatcherCodeAllocation',
                @LockMode='Exclusive',
                @LockOwner='Transaction',
                @LockTimeout=10000;
            SELECT @result;
            """, connection, transaction))
        {
            var result = Convert.ToInt32(await appLock.ExecuteScalarAsync());
            if (result < 0) throw new InvalidOperationException("Could not allocate a unique Dispatcher ID. Please try again.");
        }

        await using var nextCode = new SqlCommand("""
            SELECT ISNULL(MAX(TRY_CONVERT(int,SUBSTRING(DispatcherCode,5,26))),1000)+1
            FROM dbo.Users
            WHERE DispatcherCode LIKE N'DSP-%'
            """, connection, transaction);
        var nextId = Convert.ToInt32(await nextCode.ExecuteScalarAsync());
        return $"DSP-{nextId}";
    }

    private static async Task InsertLoginAuditAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        int? userId,
        string username,
        string? displayName,
        string? dispatcherCode,
        string role,
        string status)
    {
        await using var cmd = new SqlCommand("""
            INSERT dbo.LoginAuditLogs(UserId,Username,DisplayName,DispatcherCode,Role,LoginStatus)
            VALUES(@userId,@username,@displayName,@dispatcherCode,@role,@status)
            """, connection, transaction);
        cmd.Parameters.Add("@userId", SqlDbType.Int).Value = (object?)userId ?? DBNull.Value;
        cmd.Parameters.Add("@username", SqlDbType.NVarChar, 50).Value = username;
        cmd.Parameters.Add("@displayName", SqlDbType.NVarChar, 100).Value = (object?)displayName ?? DBNull.Value;
        cmd.Parameters.Add("@dispatcherCode", SqlDbType.NVarChar, 30).Value = (object?)dispatcherCode ?? DBNull.Value;
        cmd.Parameters.Add("@role", SqlDbType.VarChar, 20).Value = role;
        cmd.Parameters.Add("@status", SqlDbType.VarChar, 20).Value = status;
        await cmd.ExecuteNonQueryAsync();
    }

    private static void AddEmergencyParameters(SqlCommand cmd, string caller, string phone, string location, string type, EmergencySeverity severity, string notes, int userId)
    {
        cmd.Parameters.Add("@caller", SqlDbType.NVarChar, 100).Value = caller.Trim();
        cmd.Parameters.Add("@phone", SqlDbType.NVarChar, 30).Value = phone.Trim();
        cmd.Parameters.Add("@location", SqlDbType.NVarChar, 250).Value = location.Trim();
        cmd.Parameters.Add("@type", SqlDbType.NVarChar, 100).Value = type.Trim();
        cmd.Parameters.Add("@severity", SqlDbType.VarChar, 20).Value = severity.ToString();
        cmd.Parameters.Add("@notes", SqlDbType.NVarChar, -1).Value = notes.Trim();
        cmd.Parameters.Add("@userId", SqlDbType.Int).Value = userId;
    }

    private async Task<List<EmergencyLog>> QueryLogsAsync(string sql)
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync();
        await using var cmd = new SqlCommand(sql, connection);
        return await ReadLogsAsync(cmd);
    }

    private static async Task<List<EmergencyLog>> ReadLogsAsync(SqlCommand cmd)
    {
        var results = new List<EmergencyLog>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            results.Add(new EmergencyLog(
                reader.GetInt32(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4),
                Enum.Parse<EmergencySeverity>(reader.GetString(5), true), reader.IsDBNull(6) ? "" : reader.GetString(6),
                Enum.Parse<EmergencyStatus>(reader.GetString(7), true), reader.IsDBNull(8) ? null : reader.GetInt32(8),
                reader.IsDBNull(9) ? null : reader.GetString(9), reader.GetDateTime(10),
                reader.IsDBNull(11) ? null : reader.GetDateTime(11), reader.IsDBNull(12) ? null : reader.GetDateTime(12),
                reader.IsDBNull(13) ? null : reader.GetDateTime(13), reader.IsDBNull(14) ? null : reader.GetDateTime(14),
                reader.IsDBNull(15) ? null : reader.GetString(15), reader.IsDBNull(16) ? null : reader.GetString(16)));
        }
        return results;
    }
}