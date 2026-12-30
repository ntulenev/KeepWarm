using KeepWarm.InMemory;
using KeepWarm.Logic;
using KeepWarm.Models;
using KeepWarm.Persistence;
using KeepWarm.Transport;

using Microsoft.Extensions.Options;

using Xunit;

namespace KeepWarm.Tests;

public sealed class WriterRecoveryTests
{
    [PostgresFact]
    public async Task OverflowRequiresFreshEvidenceAndOnlyMarksAffectedWindowsAsync()
    {
        await using var pool = await LocalDatabase.CreatePoolAsync();
        var token = CancellationToken.None;
        var storage = new Postgres(pool);
        _ = await storage.LoadAsync(token);
        var archive = new Archive(pool);
        var clock = new Clock { Now = DateTimeOffset.FromUnixTimeSeconds(1800000000) };
        var settings = Options.Create(new Limits { Workers = 1, History = 1 });
        var registry = new Registry(clock, settings);
        using var history = new History(registry, archive, clock, new Monitoring(new MonitoringStore(pool)));
        await history.InitializeAsync(token);
        var job = new Definition(new(Guid.NewGuid()), new(1), new(new("Fixture"), new("Test"),
            new("https://example.test/"), new(600), new(5), true, new("GET", null, null)));
        _ = await storage.CommitAsync(null, job, AuditActor.System, new("create"), token);
        registry.Publish(job.Id, job);

        async Task RecordAsync(Registry target)
        {
            _ = target.Dispatch(job.Id);
            target.Finish(await target.TakeAsync(token), new(200, null, 2));
        }

        static async Task DrainAsync(History source)
        {
            using var stop = new CancellationTokenSource();
            var drain = source.DrainAsync(stop.Token);
            await stop.CancelAsync();
            await drain;
        }

        await RecordAsync(registry);
        clock.Advance(10);
        await RecordAsync(registry);
        var lost = clock.Now;
        Assert.False(history.Status.WriterHealthy);
        await DrainAsync(history);
        Assert.Equal(0, history.Status.Pending);
        Assert.False(history.Status.WriterHealthy);
        Assert.Equal(1, history.Status.Dropped);

        var restarted = new Registry(clock, settings);
        restarted.Publish(job.Id, job);
        using var resumed = new History(restarted, archive, clock, new Monitoring(new MonitoringStore(pool)));
        await resumed.InitializeAsync(token);
        Assert.False(resumed.Status.WriterHealthy);
        clock.Advance(100);
        await RecordAsync(restarted);
        await DrainAsync(resumed);
        await resumed.CleanAsync(token);
        Assert.True(resumed.Status.Operational(clock.Now));
        Assert.False(resumed.Status.Coverage(clock.Now, lost.AddMinutes(-1), lost).Missing);
        Assert.True(resumed.Status.Coverage(clock.Now, lost).Missing);
        Assert.False(resumed.Status.Coverage(clock.Now, lost.AddSeconds(1)).Missing);
        using var again = new History(new Registry(clock, settings), archive, clock, new Monitoring(new MonitoringStore(pool)));
        await again.InitializeAsync(token);
        Assert.True(again.Status.WriterHealthy);
        Assert.True(again.Status.Coverage(clock.Now, lost).Missing);
        clock.Advance(8 * 86400);
        await again.CleanAsync(token);
        Assert.True(again.Status.Operational(clock.Now));
        Assert.False(again.Status.Coverage(clock.Now, lost).Missing);
        Assert.Empty((await archive.LossAsync(DateTimeOffset.UnixEpoch, token)).Gaps);
        Assert.Equal(1, again.Status.Dropped);
    }

    [Fact]
    public void LossWindowsStayBoundedAndLateSlotsDoNotHideEarlierEvidence()
    {
        var time = DateTimeOffset.UnixEpoch;
        var loss = HistoryLoss.Empty.Record(time.AddSeconds(5)).Record(time);
        Assert.Equal(time, Assert.Single(loss.Gaps).First);
        for (var index = 1; index <= 150; index++)
        {
            loss = new HistoryLoss(loss.Count, false, loss.Gaps).Record(time.AddHours(index));
        }

        Assert.Equal(128, loss.Gaps.Length);
        Assert.Equal(time, loss.Gaps[0].First);
        Assert.Equal(time.AddHours(150), loss.Gaps[^1].Last);
        var registry = new Registry(new Clock(), Options.Create(new Limits()));
        registry.ConfirmLoss(HistoryLoss.Empty, loss);
        registry.ConfirmLoss(HistoryLoss.Empty, HistoryLoss.Empty);
        Assert.Same(loss, registry.Loss);
    }

    [PostgresFact]
    public async Task TimedOutRetryHasNoPreviousStatusInHistoryFiltersOrCsvAsync()
    {
        await using var pool = await LocalDatabase.CreatePoolAsync();
        var token = CancellationToken.None;
        _ = await new Postgres(pool).LoadAsync(token);
        var archive = new Archive(pool);
        var job = new Definition(new(Guid.NewGuid()), new(1), new(new("Probe"), new("Test"),
            new("https://example.test/"), new(600), new(5), true, new("GET", null, null)));
        var end = DateTimeOffset.FromUnixTimeSeconds(1800000000);
        var run = Run.Create(job, new(Guid.NewGuid()), null, end.AddSeconds(-2))
            .Complete(end.AddSeconds(-1), new(null, RunError.TIMEOUT, 1000, 1));
        await archive.AppendAsync([run], token);
        var query = new RunQuery(job.Id.Value, null, end, null, null, 503, null);
        Assert.Empty(await archive.PageAsync(query.Filter(end), token));
        var all = (query with { Code = null }).Filter(end);
        var saved = Assert.Single(await archive.PageAsync(all, token));
        Assert.Equal(run, saved);
        Assert.Contains(",,1000,1,", Csv.Row(saved));
    }
}
