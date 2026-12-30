using KeepWarm.Models;

namespace KeepWarm.Abstractions.Application;

/// <summary>
/// Provides the latest immutable checkpoint for reporting without database reads.
/// </summary>
public interface IMonitoringReader
{
    /// <summary>
    /// Persisted evidence, unavailable before the first observation.
    /// </summary>
    MonitoringLog? Current { get; }
}
