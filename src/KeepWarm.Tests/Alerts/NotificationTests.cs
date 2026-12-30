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
        await store.AlertsAsync(new(false, new(3), Daily: true, Weekly: true), AuditActor.System, token);
        using var host = new Portal();
        using var target = new ChannelFixture();
        var webhook = new WebhookOptions { Endpoint = new Uri("https://hook.example.test/") };
        var channels = TestDelivery.Create(target, Options.Create(webhook), Options.Create(new MessagingOptions()), store, TimeProvider.System);
        var clock = new Clock { Now = DateTimeOffset.UtcNow.AddDays(10) };
        using var worker = new Digests(store, host.Services.GetRequiredService<IHistory>(), channels, clock);
        await worker.SendAsync(DigestCadence.Daily, token);
        await worker.SendAsync(DigestCadence.Daily, token);
        await worker.SendAsync(DigestCadence.Weekly, token);
        await worker.SendAsync(DigestCadence.Weekly, token);
        Assert.Collection(target.Requests,
            daily => Assert.Contains("daily", daily.Payload),
            weekly => Assert.Contains("weekly", weekly.Payload));
        await using var results = pool.DataSource.CreateCommand(
            "SELECT count(*) FROM keepwarm_receipts WHERE channel='webhook' AND outcome='accepted'");
        Assert.Equal(2L, await results.ExecuteScalarAsync(token));
    }

    [PostgresFact]
    public async Task ReservationsSurviveInterruptionsAndExpireWithHistoryAsync()
    {
        var token = CancellationToken.None;
        await using var pool = await LocalDatabase.CreatePoolAsync();
        _ = await new Postgres(pool).LoadAsync(token);
        var store = new PortalStore(pool);
        var now = DateTimeOffset.UtcNow;
        var item = new DeliveryEvent(new(Guid.NewGuid().ToString()), DeliveryKind.Opened, now);
        await store.ReserveAsync(item, [DeliveryChannel.Webhook, DeliveryChannel.Smtp], token);
        await store.CompleteAsync(item.Key, DeliveryChannel.Webhook, DeliveryOutcome.Accepted, token);
        await store.CompleteAsync(item.Key, DeliveryChannel.Webhook, DeliveryOutcome.Rejected, token);
        var restarted = new PortalStore(pool);
        _ = await Assert.ThrowsAsync<Npgsql.PostgresException>(() =>
            restarted.ReserveAsync(item, [DeliveryChannel.Webhook, DeliveryChannel.Smtp], token));
        await using var query = pool.DataSource.CreateCommand("""
            SELECT string_agg(channel || '=' || outcome, ',' ORDER BY channel)
            FROM keepwarm_receipts
            """);
        Assert.Equal("smtp=unknown,webhook=accepted", await query.ExecuteScalarAsync(token));
        _ = await new Archive(pool).PurgeAsync(now.AddMinutes(1), token);
        Assert.Equal(DBNull.Value, await query.ExecuteScalarAsync(token));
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
        var store = services.GetRequiredService<ITestArchive>();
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
        var channels = TestDelivery.Create(target, Options.Create(webhook), Options.Create(messaging), new ReceiptLog(), TimeProvider.System);
        Assert.True(await channels.SendAsync(DeliveryMessage.Incident(new(new(Guid.NewGuid()),
            new(Guid.NewGuid()), new("Shop"), DeliveryKind.Opened, DateTimeOffset.UtcNow), null),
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
            TestDelivery.Create(services.GetRequiredService<IHttpClientFactory>(), Options.Create(options),
                Options.Create(new MessagingOptions()), new ReceiptLog(), TimeProvider.System), Options.Create(options), TimeProvider.System,
            services.GetRequiredService<IPortalRegistry>());
        var notice = new Notice(new(Guid.NewGuid()), new(Guid.NewGuid()), new("Shop"), DeliveryKind.Recovered, DateTimeOffset.UtcNow);
        Assert.True(await delivery.SendAsync(notice, CancellationToken.None));
        var envelope = await received.Task;
        Assert.Contains("recovered", envelope);
        Assert.Contains("/#history?detail=run", envelope);
        Assert.Contains(notice.EventId.Value.ToString(), envelope);
        Assert.DoesNotContain("body", envelope);
    }
}
