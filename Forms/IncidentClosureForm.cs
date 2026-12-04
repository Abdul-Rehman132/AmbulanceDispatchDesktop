using AmbulanceDispatchDesktop.Data;
using AmbulanceDispatchDesktop.Services;

namespace AmbulanceDispatchDesktop.Forms;

internal sealed class IncidentClosureForm : PageView
{
    private readonly DispatchRepository _repository;
    private readonly DispatchQueueService _service;
    private readonly int _userId;
    private readonly DataGridView _grid = Ui.Grid();

    public IncidentClosureForm(DispatchRepository repository, DispatchQueueService service, int userId) : base("Incident Closure & Handover", "Close a mission, release its ambulance, and automatically dispatch the highest-priority waiting call.")
    {
        _repository = repository; _service = service; _userId = userId;
        var row = Row();
        row.Controls.Add(Ui.Button("Refresh", () => Run(RefreshAsync, this)));
        row.Controls.Add(Ui.Button("Close & auto-reassign", () => Run(CloseSelectedAsync, this), true));
        var host = new Panel { Width = 1030, Height = 520 }; host.Controls.Add(_grid); Content.Controls.Add(host);
        Load += async (_, _) => await RefreshAsync();
    }

    private int SelectedId()
    {
        if (_grid.CurrentRow?.Cells["EmergencyLogId"].Value is not int id) throw new InvalidOperationException("Select an active emergency first.");
        return id;
    }

    private async Task RefreshAsync()
    {
        _grid.DataSource = (await _repository.GetActiveEmergenciesAsync()).Select(x => new { x.EmergencyLogId, x.CallerName, x.Location, x.Severity, x.Status, Unit = x.UnitCode ?? "—", Dispatched = x.DispatchedAt?.ToLocalTime().ToString("g"), OnScene = x.OnSceneAt?.ToLocalTime().ToString("g"), EnRouteHospital = x.EnRouteHospitalAt?.ToLocalTime().ToString("g") }).ToList();
    }

    private async Task CloseSelectedAsync()
    {
        await _repository.CloseEmergencyAsync(SelectedId());
        var count = await _service.ReassignAfterAmbulanceAvailableAsync(_userId);
        Ui.Info($"Incident closed. {count} queued call(s) dispatched using released units.");
        await RefreshAsync();
    }
}
