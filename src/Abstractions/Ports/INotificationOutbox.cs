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
    /// <returns>
    /// Transition or null.
    /// </returns>
    Task<Notice?> ClaimAsync(CancellationToken token);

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
}
