using KeepWarm.Models;

namespace KeepWarm.Abstractions.Ports;

/// <summary>
/// Process-local schedule, atomic claims and retained results.
/// </summary>
public interface IRegistry
{
    /// <summary>
    /// Reads a consistent catalogue and history snapshot.
    /// </summary>
    /// <returns>
    /// Point-in-time view.
    /// </returns>
    Snapshot Read();

    /// <summary>
    /// Publishes committed settings or removes a paused job.
    /// </summary>
    /// <param name="id">
    /// Job key.
    /// </param>
    /// <param name="value">
    /// Committed definition or null.
    /// </param>
    /// <param name="firstDue">
    /// Committed first slot for a new cadence. Omit on reload.
    /// </param>
    void Publish(JobId id, Definition? value, DateTimeOffset? firstDue = null);

    /// <summary>
    /// Suspends or resumes claims for one schedule during a persistent mutation.
    /// </summary>
    /// <param name="id">
    /// Schedule affected by the mutation.
    /// </param>
    /// <param name="pending">
    /// True until the mutation is published or rolled back.
    /// </param>
    void SetPendingChange(JobId id, bool pending);

    /// <summary>
    /// Claims all due slots or a single manual request.
    /// </summary>
    /// <param name="manual">
    /// Optional job for immediate execution.
    /// </param>
    /// <returns>
    /// Accepted manual attempt, if any.
    /// </returns>
    Attempt? Dispatch(JobId? manual = null);

    /// <summary>
    /// Waits for accepted work.
    /// </summary>
    /// <param name="token">
    /// Worker cancellation.
    /// </param>
    /// <returns>
    /// A claimed attempt.
    /// </returns>
    ValueTask<Attempt> TakeAsync(CancellationToken token);

    /// <summary>
    /// Releases a matching claim exactly once.
    /// </summary>
    /// <param name="attempt">
    /// Dispatched work.
    /// </param>
    /// <param name="result">
    /// Final transport outcome.
    /// </param>
    void Finish(Attempt attempt, Result result);

    /// <summary>
    /// Stops accepting claims and cancels work still waiting for a worker.
    /// </summary>
    void StopDispatch();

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

    /// <summary>
    /// Replaces a portal window under the scheduling lock.
    /// </summary>
    /// <param name="portal">
    /// Label.
    /// </param>
    /// <param name="window">
    /// New time bounds or null to resume.
    /// </param>
    void SetWindow(PortalName portal, Maintenance? window);
}
