using AmbulanceDispatchDesktop.Data;
using AmbulanceDispatchDesktop.Services;

namespace AmbulanceDispatchDesktop.Forms;

internal sealed class DispatchQueueForm : PageView
{
    private readonly DispatchRepository _repository;
    private readonly DispatchQueueService _service;
    private readonly int _userId;
    private readonly DataGridView _grid = Ui.Grid();

    public DispatchQueueForm(DispatchRepository repository, DispatchQueueService service, int userId) : base("Priority Queue & Dispatch", "Critical incidents dispatch first, then Urgent, then NonUrgent. Assignment is transactional.")
    {
        _repository = repository; _service = service; _userId = userId;
        var row = Row();
        row.Controls.Add(Ui.Button("Dispatch available units", () => Run(async () => { var count = await _service.DispatchAvailableQueueAsync(_userId); Ui.Info($"Dispatched {count} waiting call(s)."); await RefreshAsync(); }, this), true));
        row.Controls.Add(Ui.Button("Refresh queue", () => Run(RefreshAsync, this)));
        var host = new Panel { Width = 1000, Height = 500 }; host.Controls.Add(_grid); Content.Controls.Add(host);
        Load += async (_, _) => await RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        _grid.DataSource = (await _repository.GetWaitingEmergenciesAsync()).Select(x => new { x.EmergencyLogId, x.Severity, x.CallerName, x.CallerPhone, x.Location, x.EmergencyType, Created = x.CreatedAt.ToLocalTime().ToString("g"), x.Notes }).ToList();
    }
}
