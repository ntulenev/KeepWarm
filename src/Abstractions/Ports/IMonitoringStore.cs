using KeepWarm.Models;

namespace KeepWarm.Abstractions.Ports;

/// <summary>
/// Durable checkpoint and interruption storage for the single scheduler.
/// </summary>
public interface IMonitoringStore
{
    /// <summary>
    /// Reads the prior checkpoint and all retained gaps at startup.
    /// </summary>
    /// <param name="cutoff">
    /// First retained instant.
    /// </param>
    /// <param name="token">
    /// Startup cancellation.
    /// </param>
    Task<MonitoringLog?> LoadAsync(DateTimeOffset cutoff, CancellationToken token);

    /// <summary>
    /// Atomically advances the checkpoint and records a new interruption once.
    /// </summary>
    /// <param name="snapshot">
    /// Next observation and any gap that ends there.
    /// </param>
    /// <param name="token">
    /// Write cancellation.
    /// </param>
    Task<bool> SaveAsync(MonitoringLog snapshot, CancellationToken token);
}
