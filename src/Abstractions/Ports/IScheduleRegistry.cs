using KeepWarm.Models;

namespace KeepWarm.Abstractions.Ports;

/// <summary>
/// Coordinates committed definitions and claims.
/// </summary>
public interface IScheduleRegistry : IRegistryView
{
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
}
