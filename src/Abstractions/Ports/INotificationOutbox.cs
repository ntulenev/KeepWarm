using KeepWarm.Models;

namespace KeepWarm.Abstractions.Ports;

/// <summary>
/// Reserves durable incident transitions for webhook delivery.
/// </summary>
public interface INotificationOutbox
{
    /// <summary>
    /// Reserves one transition before attempting a webhook.
    /// </summary>
    /// <param name="token">
    /// Host cancellation.
    /// </param>
    /// <param name="blocked">
    /// Portals currently paused by a recurring rule.
    /// </param>
    /// <returns>
    /// Transition or null.
    /// </returns>
    Task<Notice?> ClaimAsync(IReadOnlyList<PortalName> blocked, CancellationToken token);

    /// <summary>
    /// Records the disposition of a reserved notification.
    /// </summary>
    /// <param name="id">
    /// Run identifier.
    /// </param>
    /// <param name="success">
    /// Delivery acknowledged.
    /// </param>
    /// <param name="token">
    /// Cancellation.
    /// </param>
    Task AcknowledgeAsync(RunId id, bool success, CancellationToken token);

    /// <summary>
    /// Reserves one completed UTC summary period if its schedule is enabled.
    /// </summary>
    /// <param name="cadence">
    /// Selected reporting schedule.
    /// </param>
    /// <param name="until">
    /// Exclusive UTC period end.
    /// </param>
    /// <param name="token">
    /// Host cancellation.
    /// </param>
    /// <returns>
    /// True if this worker should deliver the report.
    /// </returns>
    Task<bool> ReserveAsync(DigestCadence cadence, DateTimeOffset until, CancellationToken token);

    /// <summary>
    /// Records a reserved summary outcome.
    /// </summary>
    /// <param name="cadence">
    /// Selected reporting schedule.
    /// </param>
    /// <param name="until">
    /// Exclusive UTC period end.
    /// </param>
    /// <param name="success">
    /// Whether all configured channels acknowledged delivery.
    /// </param>
    /// <param name="token">
    /// Host cancellation.
    /// </param>
    Task RecordAsync(DigestCadence cadence, DateTimeOffset until, bool success, CancellationToken token);
}
