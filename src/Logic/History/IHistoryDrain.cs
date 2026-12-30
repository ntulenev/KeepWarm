using KeepWarm.Models;

namespace KeepWarm.Logic;

/// <summary>
/// Owns the single consumer, its write checkpoint and retry state.
/// </summary>
internal interface IHistoryDrain
{
    /// <summary>
    /// Restores loss evidence before the first write.
    /// </summary>
    /// <param name="cutoff">
    /// Earliest retained instant.
    /// </param>
    /// <param name="token">
    /// Host startup cancellation.
    /// </param>
    Task RestoreAsync(DateTimeOffset cutoff, CancellationToken token);

    /// <summary>
    /// Persists buffered observations until shutdown.
    /// </summary>
    /// <param name="policy">
    /// Current retention at the time of each commit.
    /// </param>
    /// <param name="token">
    /// Shutdown request.
    /// </param>
    Task RunAsync(Func<Retention> policy, CancellationToken token);

    /// <summary>
    /// Combines one consistent writer snapshot with cleanup state.
    /// </summary>
    /// <param name="policy">
    /// Current retention.
    /// </param>
    /// <param name="cleaned">
    /// Last successful cleanup.
    /// </param>
    /// <param name="deleted">
    /// Last purge count.
    /// </param>
    /// <param name="cleanupFailed">
    /// Whether the last purge failed.
    /// </param>
    HistoryStatus Inspect(Retention policy, DateTimeOffset? cleaned, long deleted, bool cleanupFailed);
}
