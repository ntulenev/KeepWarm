using KeepWarm.Logic;
using KeepWarm.Models;
using KeepWarm.Outbound;
using KeepWarm.Persistence;

using Xunit;

namespace KeepWarm.Tests;

public sealed class ContinuityTests
{
    [Fact]
    public void HealthyTicksAndClockRollbackNeverManufactureGaps()
    {
        var log = new MonitoringLog(_start, _start, false, []);
        Assert.Same(log, log.Advance(_start.AddSeconds(-1), _start, false, false));
        var regular = log.Advance(_start.AddSeconds(12), _start, false, false);
        Assert.Empty(regular.Gaps);
        var quick = regular.Advance(_start.AddSeconds(15), _start, true, false);
        Assert.Empty(quick.Gaps);
        var stalled = quick.Measure(quick.Observed, _start.AddSeconds(25), _start.AddSeconds(40));
        Assert.Equal(0, stalled!.Percentage);
        Assert.True(Assert.Single(stalled.Gaps).Estimated);
        var delayed = quick.Advance(_start.AddSeconds(40), _start, false, false);
        Assert.True(delayed.Resumed!.Estimated);
        Assert.Equal(quick.Observed, delayed.Resumed.From);
        Assert.Empty(quick.Gaps);
        Assert.Empty(delayed.Advance(_start.AddSeconds(50), delayed.Observed, false, false).Gaps);
        _ = Assert.Throws<ArgumentException>(() => log.Advance(_start, _start, true, true));
    }

    [Fact]
    public void IntersectionsAreHalfOpenAndCountOnlyTrackedTime()
    {
        var stop = _start.AddSeconds(20);
        var restart = stop.AddSeconds(30);
        var end = _start.AddSeconds(60);
        var log = new MonitoringLog(_start, end, false, [new(stop, restart, GapCause.Restart)]);
        Assert.Null(log.Measure(_start.AddDays(-1), _start));
        Assert.Empty(log.Measure(_start, stop)!.Gaps);
        Assert.Empty(log.Measure(restart, end)!.Gaps);
        var report = log.Measure(_start.AddMinutes(-1), end)!;
        Assert.Equal(50, report.Percentage);
        Assert.Equal(_start, report.From);
        var overlap = log.Measure(stop.AddSeconds(1), restart.AddSeconds(-1))!;
        Assert.Equal(0, overlap.Percentage);
        Assert.Equal(new MonitoringGap(overlap.From, overlap.To, GapCause.Restart), Assert.Single(overlap.Gaps));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new MonitoringGap(stop, stop, GapCause.Restart));
        _ = Assert.Throws<ArgumentException>(() => new MonitoringLog(end, _start, false, []));
        _ = Assert.Throws<ArgumentException>(() => new MonitoringLog(_start, end, false,
            [new(stop, restart, GapCause.Restart), new(stop, end, GapCause.Unclean)]));
    }

    [Fact]
    public async Task GracefulShutdownAndAbruptRestartUseDifferentEvidenceAsync()
    {
        var store = new TestMonitoringStore();
        var token = CancellationToken.None;
        var first = new Monitoring(store);
        Assert.Null(await first.ObserveAsync(_start, _start, false, null, token));
        var stop = _start.AddSeconds(8);
        Assert.Null(await first.ObserveAsync(stop, _start, true, null, token));
        var second = new Monitoring(store);
        var restart = stop.AddSeconds(3);
        var exact = await second.ObserveAsync(restart, _start, false, null, token);
        Assert.Equal(new MonitoringGap(stop, restart, GapCause.Restart), exact);
        Assert.Null(await second.ObserveAsync(restart, _start, false, null, token));
        var third = new Monitoring(store);
        var now = restart.AddMinutes(2);
        var cutoff = now.AddSeconds(-20);
        var estimate = await third.ObserveAsync(now, cutoff, false, null, token);
        Assert.Equal(new MonitoringGap(cutoff, now, GapCause.Unclean), estimate);
        Assert.Equal(estimate, Assert.Single(third.Current!.Gaps));
        Assert.False(await store.SaveAsync(second.Current!, token));
        var policy = new Retention(new(7), _start, cutoff);
        var status = new HistoryStatus(policy, 0, HistoryLoss.Empty, false, now, 0, false, 0)
        {
            Monitoring = third.Current
        };
        var coverage = status.Coverage(now, _start);
        Assert.True(coverage.Partial);
        Assert.True(coverage.Interrupted);
        Assert.False(coverage.Missing);
        Assert.Equal(0, coverage.Monitoring!.Percentage);
        Assert.Equal(0, status.Dropped);
        Assert.True(status.WriterHealthy);
    }

    [PostgresFact]
    public async Task CheckpointAndReceiptSurviveReloadWithoutRecountingAsync()
    {
        await using var pool = await LocalDatabase.CreatePoolAsync();
        var token = CancellationToken.None;
        var storage = new Postgres(pool);
        _ = await storage.LoadAsync(token);
        var settings = new PortalStore(pool);
        Assert.False((await settings.AlertsAsync(token)).Resumed);
        await settings.AlertsAsync(new(false, new(3), Resumed: true), AuditActor.System, token);
        await settings.AlertsAsync(new(false, new(3)), AuditActor.System, token);
        Assert.True((await settings.AlertsAsync(token)).Resumed);
        var store = new MonitoringStore(pool);
        var first = new Monitoring(store);
        var now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        var cutoff = now.AddDays(-1);
        Assert.Null(await first.ObserveAsync(now.AddMinutes(-3), cutoff, false, null, token));
        Assert.Null(await first.ObserveAsync(now.AddSeconds(-170), cutoff, false, null, token));
        var second = new Monitoring(store);
        var gap = await second.ObserveAsync(now, cutoff, false, null, token);
        Assert.NotNull(gap);
        Assert.True(gap.Estimated);
        Assert.False(await store.SaveAsync(second.Current!, token));
        _ = await storage.LoadAsync(token);
        var restored = await store.LoadAsync(cutoff, token);
        Assert.Equal(gap, Assert.Single(restored!.Gaps));
        var message = DeliveryMessage.Resumed(gap);
        Assert.Equal(DeliveryKind.Resumed, message.Item.Kind);
        Assert.True(message.Webhook.GetProperty("estimated").GetBoolean());
        var delivery = new Delivery([new StubSender(DeliveryChannel.Webhook,
            (_, _) => Task.FromResult(true))], settings, TimeProvider.System);
        Assert.True(await delivery.SendAsync(message, token));
        var archive = new Archive(pool);
        var report = await archive.TimelineAsync(new(Period.Select("1h", now.AddSeconds(1)),
            null, null, null, null, null, null, null), token);
        Assert.Equal(DeliveryKind.Resumed, Assert.Single(report.Items).Kind);
        _ = await archive.PurgeAsync(now, token);
        Assert.Empty((await store.LoadAsync(cutoff, token))!.Gaps);
    }

    private static readonly DateTimeOffset _start = DateTimeOffset.UnixEpoch.AddDays(10);
}
