namespace AmbulanceDispatchDesktop;

public enum UserRole { Admin, Dispatcher }
public enum EmergencySeverity { Critical, Urgent, NonUrgent }
public enum EmergencyStatus { Waiting, Dispatched, OnScene, EnRouteHospital, Resolved }
public enum AmbulanceStatus { Available, Maintenance, Offline, Dispatched }

public sealed record DispatchUser(int UserId, string Username, string DisplayName, UserRole Role, string? DispatcherCode = null, string? Phone = null, string? BadgeInfo = null);
public sealed record ManagedUser(int UserId, string Username, string DisplayName, UserRole Role, bool IsActive);
public sealed record DispatcherAccount(int UserId, string Username, string DisplayName, string? DispatcherCode, string? Phone, string? BadgeInfo, DateTime RegisteredAt, bool IsActive);
public sealed record LoginAuditEntry(int AuditId, int? UserId, string Username, string? DisplayName, string? DispatcherCode, string Role, string LoginStatus, DateTime LoggedInAt);
public sealed record Ambulance(int AmbulanceId, string UnitCode, string VehiclePlate, string CurrentLocation, AmbulanceStatus Status);
public sealed record EmergencyLog(
    int EmergencyLogId, string CallerName, string CallerPhone, string Location, string EmergencyType,
    EmergencySeverity Severity, string Notes, EmergencyStatus Status, int? AmbulanceId,
    string? UnitCode, DateTime CreatedAt, DateTime? DispatchedAt, DateTime? OnSceneAt,
    DateTime? EnRouteHospitalAt, DateTime? ResolvedAt, string? DispatcherName, string? DispatcherCode);
public sealed record DashboardStats(int ActiveIncidents, int AvailableAmbulances, int QueuedEmergencies, double? AverageResponseMinutes);
public sealed record AnalyticsSummary(double? AverageResponseMinutes, int Critical, int Urgent, int NonUrgent);
public sealed record LogFilter(DateTime? From, DateTime? To, EmergencySeverity? Severity, EmergencyStatus? Status, string? UnitCode, string? Keyword);

public sealed class Session
{
    public DispatchUser User { get; }
    public DateTime SignedInAt { get; } = DateTime.Now;
    public TimeSpan ShiftDuration => DateTime.Now - SignedInAt;
    public Session(DispatchUser user) => User = user;
}
