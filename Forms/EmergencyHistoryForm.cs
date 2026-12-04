using AmbulanceDispatchDesktop;
using AmbulanceDispatchDesktop.Data;

namespace AmbulanceDispatchDesktop.Forms;

internal sealed class EmergencyHistoryForm : PageView
{
    private readonly DispatchRepository _repository;
    private readonly DataGridView _grid = Ui.Grid();
    private readonly DateTimePicker _from = new() { ShowCheckBox = true, Checked = false, Width = 180 };
    private readonly DateTimePicker _to = new() { ShowCheckBox = true, Checked = false, Width = 180 };
    private readonly ComboBox _severity = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
    private readonly ComboBox _status = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
    private readonly TextBox _unit = Ui.TextBox("Ambulance unit code");
    private readonly TextBox _keyword = Ui.TextBox("Caller, phone, location, type, notes");

    public EmergencyHistoryForm(DispatchRepository repository) : base("Emergency Logs & Search", "Filter recorded incidents and double-click a row to inspect the complete incident record.")
    {
        _repository = repository;
        _severity.Items.Add("All severities"); _severity.Items.AddRange(Enum.GetNames<EmergencySeverity>()); _severity.SelectedIndex = 0;
        _status.Items.Add("All statuses"); _status.Items.AddRange(Enum.GetNames<EmergencyStatus>()); _status.SelectedIndex = 0;
        var row = Row(); row.Controls.Add(_from); row.Controls.Add(_to); row.Controls.Add(_severity); row.Controls.Add(_status); row.Controls.Add(_unit); row.Controls.Add(_keyword);
        var actions = Row(); actions.Controls.Add(Ui.Button("Search logs", () => Run(RefreshAsync, this), true)); actions.Controls.Add(Ui.Button("Clear filters", () => { _from.Checked = false; _to.Checked = false; _severity.SelectedIndex = 0; _status.SelectedIndex = 0; _unit.Clear(); _keyword.Clear(); Run(RefreshAsync, this); }));
        actions.Controls.Add(Ui.Button("Export filtered CSV", () => Run(ExportFilteredAsync, this)));
        var host = new Panel { Width = 1100, Height = 500 }; host.Controls.Add(_grid); Content.Controls.Add(host);
        _grid.CellDoubleClick += (_, _) => ShowDetails();
        Load += async (_, _) => await RefreshAsync();
    }

    private async Task<List<EmergencyLog>> CurrentFilteredLogs() => await _repository.SearchLogsAsync(new LogFilter(_from.Checked ? _from.Value.Date : null, _to.Checked ? _to.Value.Date : null, _severity.SelectedIndex > 0 ? Enum.Parse<EmergencySeverity>(_severity.Text) : null, _status.SelectedIndex > 0 ? Enum.Parse<EmergencyStatus>(_status.Text) : null, _unit.Text, _keyword.Text));

    private async Task RefreshAsync()
    {
        _grid.DataSource = (await CurrentFilteredLogs()).Select(x => new { x.EmergencyLogId, x.DispatcherCode, x.CallerName, x.CallerPhone, x.Location, x.EmergencyType, x.Severity, x.Status, Unit = x.UnitCode ?? "—", Created = x.CreatedAt.ToLocalTime().ToString("g"), Resolved = x.ResolvedAt?.ToLocalTime().ToString("g") }).ToList();
    }

    private void ShowDetails()
    {
        if (_grid.CurrentRow?.Cells["EmergencyLogId"].Value is not int id) return;
        Run(async () =>
        {
            var item = (await CurrentFilteredLogs()).FirstOrDefault(x => x.EmergencyLogId == id);
            if (item is null) return;
            Ui.Info($"Incident #{id}\nDispatcher ID: {item.DispatcherCode ?? "—"}\nCaller: {item.CallerName} ({item.CallerPhone})\nLocation: {item.Location}\nType/severity: {item.EmergencyType} / {item.Severity}\nStatus: {item.Status}\nAmbulance: {item.UnitCode ?? "Not assigned"}\nCreated: {item.CreatedAt.ToLocalTime():g}\nDispatched: {item.DispatchedAt?.ToLocalTime().ToString("g") ?? "—"}\nOn scene: {item.OnSceneAt?.ToLocalTime().ToString("g") ?? "—"}\nEn route hospital: {item.EnRouteHospitalAt?.ToLocalTime().ToString("g") ?? "—"}\nResolved: {item.ResolvedAt?.ToLocalTime().ToString("g") ?? "—"}\nDispatcher: {item.DispatcherName ?? "—"}\n\nNotes:\n{item.Notes}");
        }, this);
    }

    private async Task ExportFilteredAsync()
    {
        using var dialog = new SaveFileDialog { Filter = "CSV files (*.csv)|*.csv", FileName = $"filtered-emergency-logs-{DateTime.Now:yyyyMMdd-HHmm}.csv" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var logs = await CurrentFilteredLogs();
        await CsvExport.WriteAsync(dialog.FileName, logs);
        Ui.Info($"Exported {logs.Count} record(s) to {dialog.FileName}");
    }
}
