using System.Net;

using KeepWarm.Hosting;
using KeepWarm.Models;
using KeepWarm.Outbound;

using Microsoft.Extensions.Options;

using Xunit;

namespace KeepWarm.Tests;

public sealed class NotifierTests
{
    [Fact]
    public async Task DiagnosticMessagesUseTheInjectedClockAsync()
    {
        var clock = new Clock();
        clock.Advance(300);
        var receipts = new ReceiptLog();
        using var target = new StubTransport((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent)));
        var delivery = TestDelivery.Create(target, Options.Create(Hook()),
            Options.Create(new MessagingOptions()), receipts, clock);
        var outcome = await delivery.TestAsync(DeliveryChannel.Webhook, CancellationToken.None);
        Assert.Equal(DeliveryOutcome.Accepted, outcome);
        Assert.Equal(clock.Now, receipts.Reserved!.Time);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task RecordsTheOutcomeAndContinuesPollingAsync(bool delivered, bool rejectAcknowledgment)
    {
        var queue = new NoticeQueue(rejectAcknowledgment);
        var calls = 0;
        string? key = null;
        using var target = new StubTransport((request, _) =>
        {
            calls++;
            key = request.Headers.GetValues("Idempotency-Key").Single();
            if (!delivered)
            {
                throw new HttpRequestException();
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
        });
        using var worker = CreateWorker(queue, target);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await worker.StartAsync(timeout.Token);
        try
        {
            var receipt = await queue.Receipt.Task.WaitAsync(timeout.Token);
            Assert.Equal((queue.Pending.EventId, delivered), receipt);
            await queue.PolledAgain.Task.WaitAsync(timeout.Token);
        }
        finally
        {
            await worker.StopAsync(timeout.Token);
        }

        Assert.Equal(1, calls);
        Assert.Equal(queue.Pending.EventId.Value.ToString(), key);
    }

    [Fact]
    public async Task StoppingMidSendLeavesTheClaimUnconfirmedAsync()
    {
        var queue = new NoticeQueue();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var target = new StubTransport(async (_, token) =>
        {
            started.SetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var worker = CreateWorker(queue, target);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await worker.StartAsync(timeout.Token);
        try
        {
            await started.Task.WaitAsync(timeout.Token);
        }
        finally
        {
            await worker.StopAsync(timeout.Token);
        }

        Assert.True(worker.ExecuteTask!.IsCompleted);
        Assert.False(queue.Receipt.Task.IsCompleted);
    }

    [Fact]
    public async Task ATimeoutRemainsUnknownAsync()
    {
        using var target = new StubTransport((_, _) => throw new TaskCanceledException());
        var receipts = new ReceiptLog();
        var delivery = TestDelivery.Create(target, Options.Create(Hook()), Options.Create(new MessagingOptions()), receipts, TimeProvider.System);
        Assert.False(await delivery.SendAsync(DeliveryMessage.Test(DateTimeOffset.UtcNow), CancellationToken.None));
        Assert.Equal("unknown", receipts.Outcomes[DeliveryChannel.Webhook].Value);
    }

    [Fact]
    public async Task ReportsFailureIfAnyChannelRejectsTheMessageAsync()
    {
        var attempts = new List<string>();
        using var target = new StubTransport((request, _) =>
        {
            var host = request.RequestUri!.Host;
            attempts.Add(host);
            return Task.FromResult(new HttpResponseMessage(host == "hook.example.test"
                ? HttpStatusCode.BadGateway : HttpStatusCode.OK));
        });
        var telegram = new MessagingOptions { ChatId = "fixture", TelegramToken = Guid.NewGuid().ToString("N") };
        var receipts = new ReceiptLog();
        var message = DeliveryMessage.Test(DateTimeOffset.UtcNow);
        var channels = TestDelivery.Create(target, Options.Create(Hook()), Options.Create(telegram), receipts, TimeProvider.System);
        Assert.False(await channels.SendAsync(message, CancellationToken.None));
        Assert.Equal("rejected", receipts.Outcomes[DeliveryChannel.Webhook].Value);
        Assert.Equal("accepted", receipts.Outcomes[DeliveryChannel.Telegram].Value);
        Assert.Equal(["hook.example.test", "api.telegram.org"], attempts);
        var disabled = TestDelivery.Create(target, Options.Create(new WebhookOptions()), Options.Create(new MessagingOptions()), receipts, TimeProvider.System);
        Assert.False(await disabled.SendAsync(message, CancellationToken.None));
        Assert.Equal(2, attempts.Count);
    }

    private static Notifier CreateWorker(NoticeQueue queue, StubTransport target)
    {
        var hook = Options.Create(Hook());
        var channels = TestDelivery.Create(target, hook, Options.Create(new MessagingOptions()), new ReceiptLog(), TimeProvider.System);
        return new Notifier(queue, channels, hook, TimeProvider.System,
            new InMemory.Registry(TimeProvider.System, Options.Create(new Limits())));
    }

    private static WebhookOptions Hook() => new()
    {
        Endpoint = new Uri("https://hook.example.test/"),
        ConsoleOrigin = new Uri("https://console.example.test/")
    };
}
