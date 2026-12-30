using KeepWarm.Models;

namespace KeepWarm.Abstractions.Ports;

/// <summary>
/// Transfers metric batches and checkpoints lost observations.
/// </summary>
public interface IPendingMetrics
{
    /// <summary>
    /// Returns a queued event, waiting if needed.
    /// </summary>
    /// <param name="token">
    /// Host cancellation.
    /// </param>
    /// <returns>
    /// Next redacted event.
    /// </returns>
    ValueTask<Run> DequeueAsync(CancellationToken token);

    /// <summary>
    /// Takes another event if ready.
    /// </summary>
    /// <param name="item">
    /// Next event.
    /// </param>
    /// <returns>
    /// Whether an event was available.
    /// </returns>
    bool TryDequeue(out Run? item);

    /// <summary>
    /// Records awaiting persistence.
    /// </summary>
    int Pending { get; }

    /// <summary>
    /// Current loss evidence, including unflushed drops.
    /// </summary>
    HistoryLoss Loss { get; }

    /// <summary>
    /// Installs a checkpoint unless another event was dropped in the meantime.
    /// </summary>
    /// <param name="expected">
    /// Snapshot at the start of the storage operation.
    /// </param>
    /// <param name="saved">
    /// Restored or recovered snapshot.
    /// </param>
    void ConfirmLoss(HistoryLoss expected, HistoryLoss saved);
}
