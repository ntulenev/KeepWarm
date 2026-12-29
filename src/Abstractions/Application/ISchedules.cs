using KeepWarm.Models;

namespace KeepWarm.Abstractions.Application;

/// <summary>
/// Operates and inspects a single-host catalogue.
/// </summary>
public interface ISchedules : IScheduler
{
    /// <summary>
    /// Reads the current catalogue and retained events.
    /// </summary>
    /// <returns>
    /// Immutable snapshot.
    /// </returns>
    Snapshot Read();

    /// <summary>
    /// Validates and executes a configuration or dispatch command.
    /// </summary>
    /// <param name="change">
    /// Requested operation.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    /// <returns>
    /// New state or accepted claim.
    /// </returns>
    Task<Receipt> ExecuteAsync(Change change, CancellationToken token);

    /// <summary>
    /// Reads recent committed schedule changes.
    /// </summary>
    /// <param name="before">
    /// Exclusive change number.
    /// </param>
    /// <param name="token">
    /// Cancellation.
    /// </param>
    /// <returns>
    /// Newest first.
    /// </returns>
    Task<IReadOnlyList<AuditEntry>> ChangesAsync(long? before, CancellationToken token);

    /// <summary>
    /// Creates a validated set of paused schedules as one operation.
    /// </summary>
    /// <param name="jobs">
    /// Validated job settings.
    /// </param>
    /// <param name="actor">
    /// Account responsible.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    /// <returns>
    /// Completion after persistence and publication.
    /// </returns>
    Task ImportAsync(IReadOnlyList<JobSpec> jobs, string actor, CancellationToken token);
}
