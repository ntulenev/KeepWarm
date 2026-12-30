using KeepWarm.Models;

namespace KeepWarm.Abstractions.Ports;

/// <summary>
/// Persists safe per-channel delivery outcomes.
/// </summary>
public interface IReceipts
{
    /// <summary>
    /// Reserves all destinations with an unknown outcome before sending.
    /// </summary>
    /// <param name="item">
    /// Notification identity.
    /// </param>
    /// <param name="channels">
    /// Selected channel types.
    /// </param>
    /// <param name="token">
    /// Operation cancellation.
    /// </param>
    Task ReserveAsync(DeliveryEvent item, IReadOnlyList<DeliveryChannel> channels, CancellationToken token);

    /// <summary>
    /// Finalizes one channel independently of its siblings.
    /// </summary>
    /// <param name="key">
    /// Idempotency key.
    /// </param>
    /// <param name="channel">
    /// Channel type.
    /// </param>
    /// <param name="outcome">
    /// Safe result category.
    /// </param>
    /// <param name="token">
    /// Operation cancellation.
    /// </param>
    Task CompleteAsync(DeliveryKey key, DeliveryChannel channel, DeliveryOutcome outcome, CancellationToken token);
}
