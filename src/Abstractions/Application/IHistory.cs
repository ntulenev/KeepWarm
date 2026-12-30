using KeepWarm.Models;

namespace KeepWarm.Abstractions.Application;

/// <summary>
/// Queries retained history and administers its shared lifetime.
/// </summary>
public interface IHistory : IHistoryReader
{
    /// <summary>
    /// Counts rows that a policy change would expire.
    /// </summary>
    /// <param name="days">
    /// New duration.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    /// <returns>
    /// Estimated affected rows and UTC boundary.
    /// </returns>
    Task<RetentionPreview> PreviewAsync(RetentionDays days, CancellationToken token);

    /// <summary>
    /// Changes the retention period.
    /// </summary>
    /// <param name="days">
    /// New duration.
    /// </param>
    /// <param name="expected">
    /// Existing duration.
    /// </param>
    /// <param name="confirmed">
    /// Whether to acknowledge irreversible deletion.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    /// <returns>
    /// Applied policy.
    /// </returns>
    /// <param name="actor">
    /// Responsible account or system task.
    /// </param>
    Task<Retention> SetAsync(RetentionDays days, RetentionDays expected, bool confirmed, AuditActor actor, CancellationToken token);
}
