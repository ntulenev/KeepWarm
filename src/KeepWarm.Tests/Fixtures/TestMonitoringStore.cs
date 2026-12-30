using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;

namespace KeepWarm.Tests;

internal sealed class TestMonitoringStore : IMonitoringStore
{
    public Task<MonitoringLog?> LoadAsync(DateTimeOffset cutoff, CancellationToken token) =>
        Task.FromResult(_snapshot);

    public Task<bool> SaveAsync(MonitoringLog snapshot, CancellationToken token)
    {
        if (_snapshot?.Observed >= snapshot.Observed)
        {
            return Task.FromResult(false);
        }
        _snapshot = snapshot;
        return Task.FromResult(true);
    }

    private MonitoringLog? _snapshot;
}
