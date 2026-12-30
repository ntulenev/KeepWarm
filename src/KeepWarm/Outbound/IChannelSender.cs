using KeepWarm.Models;

namespace KeepWarm.Outbound;

/// <summary>
/// Handles one notification protocol without changing delivery receipts.
/// </summary>
internal interface IChannelSender
{
    /// <summary>
    /// Channel handled by this sender.
    /// </summary>
    DeliveryChannel Channel { get; }

    /// <summary>
    /// Whether the deployment supplies a destination.
    /// </summary>
    bool Configured { get; }

    /// <summary>
    /// Sends a single message under the coordinator's deadline.
    /// </summary>
    /// <param name="message">
    /// Prepared notification.
    /// </param>
    /// <param name="token">
    /// Cancellation or delivery deadline.
    /// </param>
    Task<bool> SendAsync(DeliveryMessage message, CancellationToken token);
}
