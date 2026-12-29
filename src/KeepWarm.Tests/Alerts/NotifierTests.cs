using System.Net;

using KeepWarm.Hosting;
using KeepWarm.Outbound;

using Microsoft.Extensions.Options;

using Xunit;

namespace KeepWarm.Tests;

public sealed class NotifierTests
{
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
        var channels = new Delivery(target, Options.Create(Hook()), Options.Create(telegram));
        Assert.False(await channels.SendAsync("opening", new { }, "test", CancellationToken.None));
        Assert.Equal(["hook.example.test", "api.telegram.org"], attempts);
        var disabled = new Delivery(target, Options.Create(new WebhookOptions()), Options.Create(new MessagingOptions()));
        Assert.False(await disabled.SendAsync("opening", new { }, "test", CancellationToken.None));
        Assert.Equal(2, attempts.Count);
    }

    private static Notifier CreateWorker(NoticeQueue queue, StubTransport target)
    {
        var hook = Options.Create(Hook());
        var channels = new Delivery(target, hook, Options.Create(new MessagingOptions()));
        return new Notifier(queue, channels, hook);
    }

    private static WebhookOptions Hook() => new()
    {
        Endpoint = new Uri("https://hook.example.test/"),
        ConsoleOrigin = new Uri("https://console.example.test/")
    };
}
