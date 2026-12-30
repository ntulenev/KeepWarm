using System.Collections.Concurrent;

using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;

namespace KeepWarm.Tests;

internal sealed class ReceiptLog : IReceipts
{
    public Task ReserveAsync(DeliveryEvent item, IReadOnlyList<DeliveryChannel> channels, CancellationToken token)
    {
        Reserved = item;
        foreach (var channel in channels)
        {
            Outcomes[channel] = DeliveryOutcome.Unknown;
        }

        return Task.CompletedTask;
    }

    public Task CompleteAsync(DeliveryKey key, DeliveryChannel channel, DeliveryOutcome outcome, CancellationToken token)
    {
        Outcomes[channel] = outcome;
        return Task.CompletedTask;
    }

    public DeliveryEvent? Reserved { get; private set; }

    public ConcurrentDictionary<DeliveryChannel, DeliveryOutcome> Outcomes { get; } = new();
}
