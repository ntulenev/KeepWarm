using System.Collections.Concurrent;

using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;

namespace KeepWarm.Tests;

internal sealed class ReceiptLog : IReceipts
{
    public Task ReserveAsync(DeliveryEvent item, string[] channels, CancellationToken token)
    {
        foreach (var channel in channels)
        {
            Outcomes[channel] = "unknown";
        }

        return Task.CompletedTask;
    }

    public Task CompleteAsync(string key, string channel, string outcome, CancellationToken token)
    {
        Outcomes[channel] = outcome;
        return Task.CompletedTask;
    }

    public ConcurrentDictionary<string, string> Outcomes { get; } = new();
}
