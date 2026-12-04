using AmbulanceDispatchDesktop.Data;

namespace AmbulanceDispatchDesktop.Forms;

internal sealed class ActiveMissionsForm : PageView
{
    private readonly DispatchRepository _repository;
    private readonly DataGridView _grid = Ui.Grid();

    public ActiveMissionsForm(DispatchRepository repository) : base("Live Active Dispatches", "Advance mission stages with timestamped updates. Select a row before using an action.")
    {
        _repository = repository;
        var row = Row();
        row.Controls.Add(Ui.Button("Refresh", () => Run(RefreshAsync, this)));
        row.Controls.Add(Ui.Button("Advance selected stage", () => Run(AdvanceSelectedAsync, this), true));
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

    private async Task AdvanceSelectedAsync() { await _repository.AdvanceStageAsync(SelectedId()); await RefreshAsync(); }
}
