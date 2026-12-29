using KeepWarm.Abstractions.Application;
using KeepWarm.Abstractions.Ports;
using KeepWarm.Hosting;
using KeepWarm.Models;
using KeepWarm.Outbound;
using KeepWarm.Persistence;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Xunit;

namespace KeepWarm.Tests;

public sealed class NotificationTests
{
    [PostgresFact]
    public async Task ReservesDailyAndWeeklySummariesOncePerPeriodAsync()
    {
        var token = CancellationToken.None;
        await using var pool = await LocalDatabase.CreatePoolAsync();
        _ = await new Postgres(pool).LoadAsync(token);
        var store = new PortalStore(pool);
        await store.AlertsAsync(false, 3, token, daily: true, weekly: true);
        using var host = new Portal();
        using var target = new ChannelFixture();
        var webhook = new WebhookOptions { Endpoint = new Uri("https://hook.example.test/") };
        var channels = new Delivery(target, Options.Create(webhook), Options.Create(new MessagingOptions()));
        var clock = new Clock { Now = DateTimeOffset.UtcNow.AddDays(10) };
        using var worker = new Digests(store, host.Services.GetRequiredService<IHistory>(), channels, clock);
        await worker.SendAsync(false, token);
        await worker.SendAsync(false, token);
        await worker.SendAsync(true, token);
        await worker.SendAsync(true, token);
        Assert.Collection(target.Requests,
            daily => Assert.Contains("daily", daily.Payload),
            weekly => Assert.Contains("weekly", weekly.Payload));
    }

    [Fact]
    public async Task SendsHeartbeatOnlyWhileReadyAsync()
    {
        var calls = 0;
        await using var target = await Fixture.StartAsync(context =>
        {
            _ = Interlocked.Increment(ref calls);
            return Task.CompletedTask;
        });
        using var host = new Portal();
        var services = host.Services;
        var store = services.GetRequiredService<TestArchive>();
        var pipeline = services.GetRequiredService<IMetricPipeline>();
        await pipeline.CleanAsync(CancellationToken.None);
        using var watchdog = ActivatorUtilities.CreateInstance<Watchdog>(services,
            Options.Create(new HeartbeatOptions { Endpoint = new Uri(target.Url) }));
        await watchdog.InspectAsync(CancellationToken.None);
        Assert.Equal(1, calls);
        store.Offline = true;
        await pipeline.CleanAsync(CancellationToken.None);
        await watchdog.InspectAsync(CancellationToken.None);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task RedactedTelegramAndWebhookFanOutWithoutSharingSecretsAsync()
    {
        using var target = new ChannelFixture();
        var token = Guid.NewGuid().ToString("N");
        var messaging = new MessagingOptions { ChatId = "fixture", TelegramToken = token };
        Assert.True(messaging.Valid());
        Assert.False(new MessagingOptions { SmtpHost = "mail.example.test" }.Valid());
        Assert.True(new MessagingOptions
        {
            SmtpHost = "mail.example.test",
            From = "test@example.test",
            To = "operator@example.test"
        }.Valid());
        var webhook = new WebhookOptions { Endpoint = new Uri("https://hook.example.test/") };
        var channels = new Delivery(target, Options.Create(webhook), Options.Create(messaging));
        Assert.True(await channels.SendAsync("opening", new { kind = "opened" }, "test",
            CancellationToken.None));
        Assert.Equal(2, target.Requests.Count);
        Assert.All(target.Requests, r => Assert.DoesNotContain(token, r.Payload));
        Assert.Contains("chat_id", target.Requests.Single(r => r.Endpoint.Host == "api.telegram.org").Payload);
    }

    [Fact]
    public async Task PostsOneRedactedTransitionWithHistoryLinkAsync()
    {
        var received = new TaskCompletionSource<string>();
        await using var target = await Fixture.StartAsync(async context =>
        {
            using var body = new StreamReader(context.Request.Body);
            received.SetResult(await body.ReadToEndAsync());
        });
        using var host = new Portal();
        var services = host.Services;
        var options = new WebhookOptions { Endpoint = new Uri(target.Url) };
        using var delivery = new Notifier(services.GetRequiredService<INotificationOutbox>(),
            new Delivery(services.GetRequiredService<IHttpClientFactory>(), Options.Create(options),
                Options.Create(new MessagingOptions())), Options.Create(options));
        var notice = new Notice(new(Guid.NewGuid()), new(Guid.NewGuid()), new("Shop"), "recovered", DateTimeOffset.UtcNow);
        Assert.True(await delivery.SendAsync(notice, CancellationToken.None));
        var envelope = await received.Task;
        Assert.Contains("recovered", envelope);
        Assert.Contains("/#history?detail=run", envelope);
        Assert.Contains(notice.EventId.Value.ToString(), envelope);
        Assert.DoesNotContain("body", envelope);
    }
}
