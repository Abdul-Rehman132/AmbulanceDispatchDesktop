using AmbulanceDispatchDesktop;
using AmbulanceDispatchDesktop.Data;

namespace AmbulanceDispatchDesktop.Forms;

internal sealed class UserAuditLogForm : PageView
{
    private readonly DispatchRepository _repository;
    private readonly DispatchUser _admin;
    private readonly DataGridView _dispatchers = Ui.Grid();
    private readonly DataGridView _loginAudit = Ui.Grid();

    public UserAuditLogForm(DispatchRepository repository, DispatchUser admin) : base("User Audit Log", "Dispatcher registrations and recent authentication activity.")
    {
        if (admin.Role != UserRole.Admin)
            throw new UnauthorizedAccessException("User audit information is available only to an authenticated Admin.");
        _repository = repository;
        _admin = admin;

        var refresh = Row();
        refresh.Controls.Add(Ui.Button("Refresh audit log", () => Run(RefreshAsync, this), true));
        Content.Controls.Add(Ui.Heading("Registered dispatchers", 15));
        var dispatcherHost = new Panel { Width = 1080, Height = 250, Margin = new Padding(0, 0, 0, 16) };
        dispatcherHost.Controls.Add(_dispatchers);
        Content.Controls.Add(dispatcherHost);
        Content.Controls.Add(Ui.Heading("Login activity (latest 1,000)", 15));
        var auditHost = new Panel { Width = 1080, Height = 420, Margin = new Padding(0, 0, 0, 10) };
        auditHost.Controls.Add(_loginAudit);
        Content.Controls.Add(auditHost);

        var refreshTimer = new System.Windows.Forms.Timer { Interval = 30000, Enabled = true };
        refreshTimer.Tick += (_, _) => Run(RefreshAsync, this);
        Disposed += (_, _) => refreshTimer.Dispose();
        Load += (_, _) => Run(RefreshAsync, this);
    }

    private async Task RefreshAsync()
    {
        var accounts = await _repository.GetDispatcherAccountsAsync(_admin);
        _dispatchers.DataSource = accounts.Select(account => new
        {
            account.DispatcherCode,
            account.DisplayName,
            account.Username,
            account.Phone,
            account.BadgeInfo,
            Registered = account.RegisteredAt.ToLocalTime().ToString("g"),
            account.IsActive
        }).ToList();

        var entries = await _repository.GetLoginAuditLogsAsync(_admin);
        _loginAudit.DataSource = entries.Select(entry => new
        {
            entry.AuditId,
            entry.UserId,
            entry.Username,
            entry.DisplayName,
            entry.DispatcherCode,
            entry.Role,
            entry.LoginStatus,
            LoggedInAt = entry.LoggedInAt.ToLocalTime().ToString("g")
        }).ToList();
    }
}
