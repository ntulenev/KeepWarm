using KeepWarm.Abstractions.Application;
using KeepWarm.Models;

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
    /// <param name="text">
    /// Plain text for people.
    /// </param>
    /// <param name="payload">
    /// Webhook envelope.
    /// </param>
    /// <param name="item">
    /// Unique message key.
    /// </param>
    /// <param name="token">
    /// Host cancellation.
    /// </param>
    /// <returns>
    /// Success for every selected channel.
    /// </returns>
    Task<bool> SendAsync(string text, object payload, DeliveryEvent item, CancellationToken token);
}
