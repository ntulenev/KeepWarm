using KeepWarm.Abstractions.Application;
using KeepWarm.Abstractions.Ports;
using KeepWarm.Hosting;
using KeepWarm.Logic;
using KeepWarm.Models;
using KeepWarm.Outbound;
using KeepWarm.Persistence;
using KeepWarm.Transport;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Xunit;

namespace KeepWarm.Tests;

public sealed class MissedAlertTests
{
    [PostgresFact]
    public async Task MissesGroupByPortalAndRearmOnlyAfterAnAttemptAsync()
    {
        var token = CancellationToken.None;
        await using var pool = await LocalDatabase.CreatePoolAsync();
        var storage = new Postgres(pool);
        _ = await storage.LoadAsync(token);
        var settings = new PortalStore(pool);
        var queue = new MissedAlertsStore(pool);
        Assert.False(await queue.EnabledAsync(token));
        var archive = new Archive(pool);
        using var host = new Portal();
        var service = host.Services.GetRequiredService<ISchedules>();
        var registry = host.Services.GetRequiredService<IRegistry>();
        using var history = new History(registry, archive, TimeProvider.System);
        await history.InitializeAsync(token);
        using var target = new ChannelFixture();
        var webhook = new WebhookOptions { Endpoint = new Uri("https://hook.example.test/") };
        var channels = TestDelivery.Create(target, Options.Create(webhook), Options.Create(new MessagingOptions()), settings, TimeProvider.System);
        using var worker = new MissedAlerts(service, history, queue, channels, TimeProvider.System);
        await worker.InspectAsync(token);
        await settings.AlertsAsync(new(true, new(1), Missed: true), AuditActor.System, token);
        Assert.True((await settings.AlertsAsync(token)).Missed);
        await worker.InspectAsync(token);

        var now = DateTimeOffset.UtcNow;
        async Task<Definition> AddAsync(string name, bool enabled = true)
        {
            var job = new Definition(new(Guid.NewGuid()), new(1), new(new(name), new("Probe"),
                new("https://example.test/"), new(600), new(10), enabled, new("GET", null, null), new("Shop")));
            _ = await storage.CommitAsync(null, job, new("admin:alice"), new("create"), token);
            registry.Publish(job.Id, job);
            return job;
        }

        Run Skip(Definition job, int offset, string reason = "capacity")
        {
            return Run.Create(job, new(Guid.NewGuid()), now.AddSeconds(-offset), null, reason);
        }

        var first = await AddAsync("First");
        var second = await AddAsync("Second");
        var paused = await AddAsync("Paused", false);
        var quiet = await AddAsync("Maintenance");
        await archive.AppendAsync([Skip(first, 695), Skip(second, 692), Skip(paused, 690),
            Skip(paused, 90), Skip(quiet, 680), Skip(quiet, 80, "maintenance")], token);
        await worker.InspectAsync(token);
        Assert.Empty(target.Requests);
        await archive.AppendAsync([Skip(first, 95), Skip(second, 92)], token);
        await worker.InspectAsync(token);
        var sent = Assert.Single(target.Requests);
        Assert.Contains(first.Id.Value.ToString(), sent.Payload);
        Assert.Contains(second.Id.Value.ToString(), sent.Payload);
        Assert.DoesNotContain(quiet.Id.Value.ToString(), sent.Payload);
        Assert.DoesNotContain(paused.Id.Value.ToString(), sent.Payload);
        Assert.DoesNotContain("example.test", sent.Payload);
        _ = await storage.LoadAsync(token);
        using var restarted = new MissedAlerts(service, history, new MissedAlertsStore(pool), channels, TimeProvider.System);
        await archive.AppendAsync([Skip(first, 75), Skip(second, 72)], token);
        await restarted.InspectAsync(token);
        _ = Assert.Single(target.Requests);

        var failure = Run.Create(first, new(Guid.NewGuid()), now.AddSeconds(-70), now.AddSeconds(-70)) with
        {
            Finish = now.AddSeconds(-69),
            Result = new(503, "http", 1000)
        };
        await archive.AppendAsync([failure, Skip(first, 50)], token);
        await restarted.InspectAsync(token);
        _ = Assert.Single(target.Requests);
        await archive.AppendAsync([Skip(first, 30), Skip(second, 27)], token);
        await restarted.InspectAsync(token);
        Assert.Equal(2, target.Requests.Count);
        Assert.DoesNotContain(second.Id.Value.ToString(), target.Requests.Last().Payload);
        var filter = new RunQuery(first.Id.Value, null, null, null, null, null, null).Filter(DateTimeOffset.UtcNow);
        var timeline = await archive.TimelineAsync(filter, token);
        Assert.Equal(2, timeline.Items.Count(e => e.Kind == DeliveryKind.Missed));
        Assert.Equal("open", timeline.Items.Single(e => e.Kind == DeliveryKind.Opened).State.Value);
        Assert.Equal(1, timeline.Opened);
    }
}
