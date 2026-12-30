using System.Collections.Immutable;

using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;

namespace KeepWarm.Outbound;

/// <summary>
/// Reserves each delivery once and records independent per-channel outcomes.
/// </summary>
/// <param name="senders">
/// Protocol adapters in registration order.
/// </param>
/// <param name="receipts">
/// Durable channel reservations.
/// </param>
/// <param name="clock">
/// Source of time and deadlines.
/// </param>
internal sealed class Delivery(IEnumerable<IChannelSender> senders, IReceipts receipts, TimeProvider clock) : IDelivery
{
    /// <inheritdoc/>
    public bool Configured => !_senders.IsEmpty;

    /// <inheritdoc/>
    public IReadOnlyList<DeliveryChannel> Channels =>
        [.. _senders.Select(sender => sender.Channel)];

    /// <inheritdoc/>
    public async Task<DeliveryOutcome> TestAsync(DeliveryChannel channel, CancellationToken token)
    {
        var sender = _senders.SingleOrDefault(candidate => candidate.Channel == channel) ??
            throw new InvalidFieldException("channel", "Choose a configured channel.");
        var message = DeliveryMessage.Test(clock.GetUtcNow());
        await receipts.ReserveAsync(message.Item, [channel], token);
        return await DeliverAsync(sender, message, token);
    }

    /// <inheritdoc/>
    public async Task<bool> SendAsync(DeliveryMessage message, CancellationToken token)
    {
        if (!Configured)
        {
            return false;
        }

        await receipts.ReserveAsync(message.Item, Channels, token);
        var sends = _senders.Select(sender => DeliverAsync(sender, message, token));
        return (await Task.WhenAll(sends)).All(outcome => outcome == DeliveryOutcome.Accepted);
    }

    private async Task<DeliveryOutcome> DeliverAsync(IChannelSender sender, DeliveryMessage message,
        CancellationToken token)
    {
        using var timer = new CancellationTokenSource(_deadline, clock);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token, timer.Token);
        DeliveryOutcome outcome;
        try
        {
            var accepted = await sender.SendAsync(message, limit.Token);
            outcome = accepted ? DeliveryOutcome.Accepted : DeliveryOutcome.Rejected;
        }
        catch (Exception) when (!token.IsCancellationRequested)
        {
            outcome = DeliveryOutcome.Unknown;
        }

        await receipts.CompleteAsync(message.Item.Key, sender.Channel, outcome, token);
        return outcome;
    }

    private static readonly TimeSpan _deadline = TimeSpan.FromSeconds(10);
    private readonly ImmutableArray<IChannelSender> _senders =
        [.. senders.Where(sender => sender.Configured)];
}
