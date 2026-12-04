using AmbulanceDispatchDesktop;
using AmbulanceDispatchDesktop.Data;

namespace AmbulanceDispatchDesktop.Forms;

internal sealed class CommandCenterForm : PageView
{
    private readonly DispatchRepository _repository;
    private readonly Label _stats = new() { AutoSize = true, Font = new Font("Segoe UI", 13, FontStyle.Bold), ForeColor = Ui.Ink, Padding = new Padding(14), BackColor = Color.White };
    private readonly DataGridView _grid = Ui.Grid();

    public CommandCenterForm(DispatchRepository repository, UserRole role, Action<string> navigate) : base("Dispatch Command Center", "Live operational overview and role-specific access to dispatch operations.")
    {
        _repository = repository;
        var actions = Row();
        if (role == UserRole.Admin)
        {
            actions.Controls.Add(Ui.Button("Fleet readiness", () => navigate("Fleet Readiness"), true));
            actions.Controls.Add(Ui.Button("Analytics & reports", () => navigate("Analytics & Reports")));
            actions.Controls.Add(Ui.Button("Profile & system", () => navigate("Profile & System")));
        }
        else
        {
            actions.Controls.Add(Ui.Button("New emergency call", () => navigate("New Emergency Call"), true));
            actions.Controls.Add(Ui.Button("Open dispatch queue", () => navigate("Dispatch Queue")));
            actions.Controls.Add(Ui.Button("View active missions", () => navigate("Active Missions")));
        }
        Content.Controls.Add(_stats);
        Content.Controls.Add(Ui.Heading("Recent emergency activity", 15));
        var gridHost = new Panel { Width = 1000, Height = 330, Margin = new Padding(0, 0, 0, 10) };
        gridHost.Controls.Add(_grid); Content.Controls.Add(gridHost);
        var refreshTimer = new System.Windows.Forms.Timer { Interval = 15000, Enabled = true };
        refreshTimer.Tick += (_, _) => Run(RefreshAsync, this);
        Disposed += (_, _) => refreshTimer.Dispose();
        Load += async (_, _) => await RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        var s = await _repository.GetDashboardStatsAsync();
        _stats.Text = $"Active incidents: {s.ActiveIncidents}     Available ambulances: {s.AvailableAmbulances}     Waiting queue: {s.QueuedEmergencies}     Average response: {(s.AverageResponseMinutes?.ToString("0.0") ?? "—")} min";
        _grid.DataSource = (await _repository.SearchLogsAsync(new LogFilter(null, null, null, null, null, null))).Take(30)
            .Select(x => new { x.EmergencyLogId, x.CallerName, x.Location, x.Severity, x.Status, Ambulance = x.UnitCode ?? "—", Created = x.CreatedAt.ToLocalTime().ToString("g") }).ToList();
    }
}
