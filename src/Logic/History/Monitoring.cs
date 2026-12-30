using KeepWarm.Abstractions.Application;
using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;

namespace KeepWarm.Logic;

/// <summary>
/// Publishes immutable monitoring history after the durable write succeeds.
/// </summary>
/// <param name="store">
/// Checkpoint storage.
/// </param>
public sealed class Monitoring(IMonitoringStore store) : IMonitoring
{
    /// <inheritdoc/>
    public MonitoringLog? Current => _current;

    /// <inheritdoc/>
    public async Task<MonitoringGap?> ObserveAsync(DateTimeOffset instant, DateTimeOffset cutoff,
        bool stopping, Snapshot? schedule, CancellationToken token)
    {
        var restart = _current == null;
        var previous = _current ?? await store.LoadAsync(cutoff, token);
        var next = previous == null ? new MonitoringLog(instant, instant, stopping, []) :
            previous.Advance(instant, cutoff, restart && !stopping, stopping, schedule);
        if (ReferenceEquals(previous, next))
        {
            _current = previous;
            return null;
        }
        if (!await store.SaveAsync(next, token))
        {
            _current = await store.LoadAsync(cutoff, token);
            return null;
        }
        _current = next;
        return next.Resumed;
    }

    private volatile MonitoringLog? _current;
}
