using KeepWarm.Models;

namespace KeepWarm.Abstractions.Ports;

/// <summary>
/// Rehydrates job health and synchronizes retention.
/// </summary>
public interface IHistoryBuffer : IPendingMetrics
{
    /// <summary>
    /// Sets the active retention boundary.
    /// </summary>
    /// <param name="policy">
    /// Current global retention.
    /// </param>
    void Configure(Retention policy);

    /// <summary>
    /// Rehydrates a job's retained health.
    /// </summary>
    /// <param name="health">
    /// Previous results.
    /// </param>
    void Restore(Health health);
}
