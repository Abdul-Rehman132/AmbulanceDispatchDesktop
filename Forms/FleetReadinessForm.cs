using AmbulanceDispatchDesktop;
using AmbulanceDispatchDesktop.Data;
using AmbulanceDispatchDesktop.Services;

namespace AmbulanceDispatchDesktop.Forms;

internal sealed class FleetReadinessForm : PageView
{
    private readonly DispatchRepository _repository;
    private readonly DispatchQueueService _service;
    private readonly DispatchUser _admin;
    private readonly int _userId;
    private readonly DataGridView _grid = Ui.Grid();

    public FleetReadinessForm(DispatchRepository repository, DispatchQueueService service, DispatchUser admin) : base("Fleet & Ambulance Readiness", "Admin fleet controls. Making a unit Available automatically dispatches the highest-priority waiting call.")
    {
        if (admin.Role != UserRole.Admin)
            throw new UnauthorizedAccessException("Fleet readiness is available only to an authenticated Admin.");
        _repository = repository; _service = service; _admin = admin; _userId = admin.UserId;
        var unit = Ui.TextBox("Unit code"); var plate = Ui.TextBox("Vehicle plate"); var location = Ui.TextBox("Current location");
        var row = Row(); row.Controls.Add(unit); row.Controls.Add(plate); row.Controls.Add(location);
        row.Controls.Add(Ui.Button("Add ambulance", () => Run(async () => { if (string.IsNullOrWhiteSpace(unit.Text) || string.IsNullOrWhiteSpace(plate.Text) || string.IsNullOrWhiteSpace(location.Text)) throw new InvalidOperationException("All ambulance fields are required."); await repository.AddAmbulanceAsync(_admin, unit.Text, plate.Text, location.Text); unit.Clear(); plate.Clear(); location.Clear(); await RefreshAsync(); }, this), true));
        var status = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200, Font = new Font("Segoe UI", 10), Margin = new Padding(0, 0, 16, 12) };
        status.Items.AddRange(new object[] { AmbulanceStatus.Available, AmbulanceStatus.Maintenance, AmbulanceStatus.Offline });
        status.SelectedIndex = 0;
        var controls = Row(); controls.Controls.Add(status);
        controls.Controls.Add(Ui.Button("Set selected status", () => Run(async () => { if (_grid.CurrentRow?.Cells["AmbulanceId"].Value is not int id) throw new InvalidOperationException("Select an ambulance first."); var selectedStatus = (AmbulanceStatus)status.SelectedItem!; await repository.SetAmbulanceStatusAsync(_admin, id, selectedStatus); if (selectedStatus == AmbulanceStatus.Available) { var count = await _service.DispatchAvailableQueueAsync(_userId); if (count > 0) Ui.Info($"Unit available. Automatically dispatched {count} queued call(s)."); } await RefreshAsync(); }, this)));
        controls.Controls.Add(Ui.Button("Refresh", () => Run(RefreshAsync, this)));
        var host = new Panel { Width = 1000, Height = 450 }; host.Controls.Add(_grid); Content.Controls.Add(host);
        Load += async (_, _) => await RefreshAsync();
    }

    private async Task RefreshAsync() => _grid.DataSource = (await _repository.GetAmbulancesAsync(_admin)).Select(a => new { a.AmbulanceId, a.UnitCode, a.VehiclePlate, a.CurrentLocation, a.Status }).ToList();
}
