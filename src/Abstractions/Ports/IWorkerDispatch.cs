using KeepWarm.Models;

namespace KeepWarm.Abstractions.Ports;

/// <summary>
/// Consumes and finishes accepted attempts.
/// </summary>
public interface IWorkerDispatch
{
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
