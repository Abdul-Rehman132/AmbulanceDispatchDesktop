using AmbulanceDispatchDesktop.Data;

namespace AmbulanceDispatchDesktop.Services;

public sealed class DispatchQueueService
{
    private readonly DispatchRepository _repository;

    public DispatchQueueService(DispatchRepository repository) => _repository = repository;

    public async Task<int> DispatchAvailableQueueAsync(int userId)
    {
        var waiting = await _repository.GetWaitingEmergenciesAsync();
        var queue = new PriorityQueue<int, int>();
        var ordinal = 0;
        foreach (var emergency in waiting)
        {
            var severity = emergency.Severity switch
            {
                EmergencySeverity.Critical => 0,
                EmergencySeverity.Urgent => 1,
                _ => 2
            };
            queue.Enqueue(emergency.EmergencyLogId, severity * (waiting.Count + 1) + ordinal++);
        }

        var count = 0;
        while (queue.TryDequeue(out _, out _))
        {
            if (await _repository.DispatchNextAsync(userId) == 0) break;
            count++;
        }
        return count;
    }

    public Task<int> ReassignAfterAmbulanceAvailableAsync(int userId) => DispatchAvailableQueueAsync(userId);
}
