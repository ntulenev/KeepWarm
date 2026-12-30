using KeepWarm.Models;
using KeepWarm.Outbound;

using Xunit;

namespace KeepWarm.Tests;

public sealed class DeliveryTests
{
    [Fact]
    public async Task ReservesBeforeSendingAndRecordsEachOutcomeIndependentlyAsync()
    {
        var log = new ReceiptLog();
        var clock = new Clock();
        var message = DeliveryMessage.Test(clock.Now);
        var started = new List<DeliveryChannel>();
        StubSender Sender(DeliveryChannel channel, bool accepted)
        {
            return new(channel, (sent, _) =>
            {
                if (log.Reserved == sent.Item && log.Outcomes.Count == 2)
                {
                    started.Add(channel);
                }

                return Task.FromResult(accepted);
            });
        }

        var delivery = new Delivery([Sender(DeliveryChannel.Smtp, false),
            Sender(DeliveryChannel.Telegram, true)], log, clock);
        Assert.False(await delivery.SendAsync(message, CancellationToken.None));
        Assert.Equal([DeliveryChannel.Smtp, DeliveryChannel.Telegram], started);
        Assert.Equal(DeliveryOutcome.Rejected, log.Outcomes[DeliveryChannel.Smtp]);
        Assert.Equal(DeliveryOutcome.Accepted, log.Outcomes[DeliveryChannel.Telegram]);
    }

    [Fact]
    public async Task CancellationIsPropagatedAndCannotCreateAnAcknowledgmentAsync()
    {
        using var stop = new CancellationTokenSource();
        var log = new ReceiptLog();
        var clock = new Clock();
        var sender = new StubSender(DeliveryChannel.Webhook, async (_, token) =>
        {
            await stop.CancelAsync();
            token.ThrowIfCancellationRequested();
            return true;
        });
        var delivery = new Delivery([sender], log, clock);
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            delivery.TestAsync(sender.Channel, stop.Token));
        Assert.Equal(DeliveryOutcome.Unknown, log.Outcomes[DeliveryChannel.Webhook]);
    }

    [Fact]
    public void MissedChecksRequireAClaimAndAffectedSchedules()
    {
        var portal = new PortalName("Shop");
        var item = new DeliveryEvent(new("test"), DeliveryKind.Test, DateTimeOffset.UnixEpoch);
        _ = Assert.Throws<InvalidFieldException>(() =>
            DeliveryMessage.Missed(item, portal, [new(Guid.NewGuid())]));
        _ = Assert.Throws<InvalidFieldException>(() =>
            DeliveryMessage.Missed(new(item.Key, DeliveryKind.Missed, item.Time), portal, []));
    }
}
