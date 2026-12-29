using KeepWarm.Models;

namespace KeepWarm.Abstractions.Application;

/// <summary>
/// Lifecycle operations reserved for background workers.
/// </summary>
public interface IMetricPipeline
{
    /// <summary>
    /// Health and cleanup status.
    /// </summary>
    HistoryStatus Status { get; }

    /// <summary>
    /// Loads retention and health after catalogue startup.
    /// </summary>
    /// <param name="token">
    /// Host cancellation.
    /// </param>
    /// <returns>
    /// Initialization completion.
    /// </returns>
    Task InitializeAsync(CancellationToken token);

    /// <summary>
    /// Writes pending events until shutdown.
    /// </summary>
    /// <param name="token">
    /// Host cancellation.
    /// </param>
    /// <returns>
    /// Completion of delivery.
    /// </returns>
    Task DrainAsync(CancellationToken token);

    /// <summary>
    /// Removes expired history without blocking dispatch.
    /// </summary>
    /// <param name="token">
    /// Host cancellation.
    /// </param>
    /// <returns>
    /// Cleanup completion.
    /// </returns>
    Task CleanAsync(CancellationToken token);
}
