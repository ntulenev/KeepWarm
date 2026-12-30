using KeepWarm.Abstractions.Application;

namespace KeepWarm.Outbound;

/// <summary>
/// Delivery contract shared by incident and summary workers.
/// </summary>
internal interface IDelivery : IChannelDiagnostics
{
    /// <summary>
    /// Whether a channel has been configured.
    /// </summary>
    bool Configured { get; }

    /// <summary>
    /// Delivers one redacted message to all configured recipients.
    /// </summary>
    /// <param name="message">
    /// Typed message with its receipt identity and redacted content.
    /// </param>
    /// <param name="token">
    /// Host cancellation.
    /// </param>
    /// <returns>
    /// Success for every selected channel.
    /// </returns>
    Task<bool> SendAsync(DeliveryMessage message, CancellationToken token);
}
