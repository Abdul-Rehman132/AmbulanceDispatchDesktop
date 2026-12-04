using AmbulanceDispatchDesktop;
using AmbulanceDispatchDesktop.Data;

namespace AmbulanceDispatchDesktop.Forms;

internal sealed class AnalyticsReportsForm : PageView
{
    private readonly DispatchRepository _repository;
    private readonly DispatchUser _admin;

    public AnalyticsReportsForm(DispatchRepository repository, DispatchUser admin) : base("Response Analytics & CSV Reports", "Response time is measured from emergency creation to dispatch; CSV export uses the log filters.")
    {
        if (admin.Role != UserRole.Admin)
            throw new UnauthorizedAccessException("Analytics and reports are available only to an authenticated Admin.");
        _repository = repository;
        _admin = admin;
        var summary = new Label { AutoSize = true, Font = new Font("Segoe UI", 14, FontStyle.Bold), ForeColor = Ui.Ink, Padding = new Padding(16), BackColor = Color.White };
        Content.Controls.Add(summary);
        var row = Row();
        row.Controls.Add(Ui.Button("Refresh analytics", () => Run(RefreshAsync, this)));
        row.Controls.Add(Ui.Button("Export all logs to CSV", () => Run(ExportAllAsync, this), true));
        Load += async (_, _) => await RefreshAsync();

        async Task RefreshAsync()
        {
            var a = await repository.GetAnalyticsAsync(_admin);
            summary.Text = $"Average response time: {(a.AverageResponseMinutes?.ToString("0.0") ?? "No data")} min\nCritical incidents: {a.Critical}     Urgent: {a.Urgent}     Non-urgent: {a.NonUrgent}";
        }
    }

    private async Task ExportAllAsync()
    {
        using var dialog = new SaveFileDialog { Filter = "CSV files (*.csv)|*.csv", FileName = $"emergency-logs-{DateTime.Now:yyyyMMdd-HHmm}.csv" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var logs = await _repository.GetAllLogsForAdminAsync(_admin);
        await CsvExport.WriteAsync(dialog.FileName, logs);
        Ui.Info($"Exported {logs.Count} record(s) to {dialog.FileName}");
    }
}
