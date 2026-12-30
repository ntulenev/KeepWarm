using KeepWarm.Models;

namespace KeepWarm.InMemory;

/// <summary>
/// Accounts for queued and running work under one worker limit.
/// </summary>
internal interface IJobDispatch
{
    /// <summary>
    /// Whether the worker is shutting down.
    /// </summary>
    bool Stopped { get; }

    /// <summary>
    /// Whether one more worker can accept a claim.
    /// </summary>
    bool Available { get; }

    /// <summary>
    /// Reserves a worker and enqueues the claim.
    /// </summary>
    /// <param name="attempt">
    /// Accepted work.
    /// </param>
    void Accept(Attempt attempt);

    /// <summary>
    /// Releases a completed or cancelled claim.
    /// </summary>
    void Release();

    /// <summary>
    /// Waits for the next accepted claim.
    /// </summary>
    /// <param name="token">
    /// Shutdown cancellation.
    /// </param>
    ValueTask<Attempt> TakeAsync(CancellationToken token);

    /// <summary>
    /// Stops dispatch and cancels claims that have not started.
    /// </summary>
    /// <param name="cancel">
    /// Completes a pending claim.
    /// </param>
    void Stop(Action<Attempt> cancel);
}
