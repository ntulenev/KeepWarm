using KeepWarm.Models;

namespace KeepWarm.Abstractions.Application;

/// <summary>
/// Single writer of scheduler observations over the host lifetime.
/// </summary>
public interface IMonitoring : IMonitoringReader
{
    /// <summary>
    /// Saves an observation and returns a newly committed interruption once.
    /// </summary>
    /// <param name="instant">
    /// Last scheduler activity.
    /// </param>
    /// <param name="cutoff">
    /// Shared history boundary.
    /// </param>
    /// <param name="stopping">
    /// Whether dispatch is ending.
    /// </param>
    /// <param name="token">
    /// Write cancellation.
    /// </param>
    Task<MonitoringGap?> ObserveAsync(DateTimeOffset instant, DateTimeOffset cutoff,
        bool stopping, CancellationToken token);
}
