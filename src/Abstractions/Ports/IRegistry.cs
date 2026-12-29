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
    void Publish(JobId id, Definition? value);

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
}
