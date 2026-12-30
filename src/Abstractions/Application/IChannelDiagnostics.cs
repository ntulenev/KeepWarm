using KeepWarm.Models;

namespace KeepWarm.Abstractions.Application;

/// <summary>
/// Lists configured channel types and allows one synthetic delivery.
/// </summary>
public interface IChannelDiagnostics
{
    /// <summary>
    /// Configured destination types without private addresses.
    /// </summary>
    IReadOnlyList<DeliveryChannel> Channels { get; }

    /// <summary>
    /// Sends a marked test without creating a run or incident.
    /// </summary>
    /// <param name="channel">
    /// One configured destination type.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    Task<DeliveryOutcome> TestAsync(DeliveryChannel channel, CancellationToken token);
}
