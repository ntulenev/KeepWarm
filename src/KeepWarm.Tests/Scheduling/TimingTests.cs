using KeepWarm.InMemory;
using KeepWarm.Models;

using Microsoft.Extensions.Options;

using Xunit;

namespace KeepWarm.Tests;

public sealed class TimingTests
{
    [Fact]
    public void CrossJobUpdatesAndStaleRevisionsLeaveOriginalStateIntact()
    {
        var clock = new Clock();
        var store = Create(clock);
        var first = Add(store);
        var second = Add(store);
        var job = new Job(first, clock.Now);
        var original = job.State;
        _ = Assert.Throws<RejectedException>(() => job.Apply(first, clock.Now));
        _ = Assert.Throws<RejectedException>(() => job.Apply(second with { Revision = new(2) }, clock.Now));
        _ = Assert.Throws<ArgumentException>(() => store.Publish(first.Id, second));
        _ = Assert.Throws<ArgumentException>(() => store.SetWindow(new("A"),
            new(new("B"), clock.Now, clock.Now.AddHours(1))));
        Assert.Equal(original, job.State);
    }

    [Fact]
    public void RetentionPreviewRequiresANonnegativeCountAndNormalizesTheCutoff()
    {
        var cutoff = DateTimeOffset.UnixEpoch.ToOffset(TimeSpan.FromHours(2));
        var preview = new RetentionPreview(long.MaxValue, cutoff);
        Assert.Equal(long.MaxValue, preview.Count);
        Assert.Equal(DateTimeOffset.UnixEpoch, preview.Cutoff);
        Assert.Equal(TimeSpan.Zero, preview.Cutoff.Offset);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new RetentionPreview(-1, cutoff));
    }

    [Fact]
    public async Task PreviewCountsOnlyEarlierEventsWithoutApplyingThePolicyAsync()
    {
        var clock = new Clock { Now = DateTimeOffset.UnixEpoch.AddDays(10) };
        var store = Create(clock);
        var job = Add(store);
        var cutoff = clock.Now.AddDays(-2);
        var archive = new TestArchive(store)
        {
            Retained =
            [
                Run.Create(job, new(Guid.NewGuid()), cutoff.AddTicks(-1), null, "capacity"),
                Run.Create(job, new(Guid.NewGuid()), cutoff, null, "capacity")
            ]
        };
        using var history = new Logic.History(store, archive, clock, archive);
        await history.InitializeAsync(CancellationToken.None);
        var preview = await history.PreviewAsync(new(2), CancellationToken.None);
        Assert.Equal(new RetentionPreview(1, cutoff), preview);
        Assert.Equal(7, history.Status.Policy.Days.Value);
    }

    [Fact]
    public async Task HistoryPolicyRequiresCurrentValueAndReductionConfirmationAsync()
    {
        var clock = new Clock { Now = DateTimeOffset.UnixEpoch.AddDays(10) };
        var store = Create(clock);
        var archive = new TestArchive(store);
        using var history = new Logic.History(store, archive, clock, archive);
        await history.InitializeAsync(CancellationToken.None);
        var cancellation = CancellationToken.None;
        var preview = await history.PreviewAsync(new(2), cancellation);
        Assert.Equal(0, preview.Count);
        Assert.Equal(clock.Now.AddDays(-2), preview.Cutoff);
        var error = await Assert.ThrowsAsync<RejectedException>(() =>
            history.SetAsync(new(2), new(7), false, AuditActor.System, cancellation));
        Assert.Equal("confirm_retention", error.Code.Value);
        _ = await history.SetAsync(new(2), new(7), true, AuditActor.System, cancellation);
        _ = await Assert.ThrowsAsync<RejectedException>(() => history.SetAsync(new(1), new(7), true, AuditActor.System, cancellation));
        var increased = await history.SetAsync(new(30), new(2), false, AuditActor.System, cancellation);
        Assert.Equal(preview.Cutoff, increased.Cutoff(clock.Now));
    }

    [Fact]
    public async Task StreakExpiresIndividualFailuresEvenWithPendingWritesAsync()
    {
        var clock = new Clock { Now = DateTimeOffset.UnixEpoch.AddDays(10) };
        var store = Create(clock);
        store.Configure(new(new(7), clock.Now, DateTimeOffset.UnixEpoch));
        var job = Add(store);
        var failure = new Result(503, "http", 12);
        _ = store.Dispatch(job.Id);
        store.Finish(await store.TakeAsync(default), failure);
        clock.Now = clock.Now.AddDays(3);
        _ = store.Dispatch(job.Id);
        store.Finish(await store.TakeAsync(default), failure);
        Assert.Equal(2, store.Pending);
        Assert.Equal(2, store.Read().Jobs.Single().Streak);
        store.Configure(new(new(1), clock.Now, DateTimeOffset.UnixEpoch));
        Assert.Equal(1, store.Read().Jobs.Single().Streak);
        clock.Now = clock.Now.AddDays(1);
        _ = store.Dispatch(job.Id);
        var active = await store.TakeAsync(default);
        Assert.Equal(1, store.Read().Jobs.Single().Streak);
        clock.Now = clock.Now.AddTicks(1);
        store.Finish(active, new(200, null, 2));
        var state = store.Read().Jobs.Single();
        Assert.Equal(0, state.Streak);
        Assert.Null(state.Failure);
        Assert.False(state.Latest!.Recovery);
    }

    [Fact]
    public void MaintenanceSkipsSlotsAndResumesOnTime()
    {
        var clock = new Clock();
        var store = Create(clock);
        var job = Add(store);
        store.SetWindow(job.Spec.Portal, new(job.Spec.Portal, clock.Now, clock.Now.AddSeconds(180)));
        clock.Advance(120);
        _ = store.Dispatch();
        var state = store.Read();
        Assert.Null(state.Jobs.Single().Active);
        Assert.Equal(2, state.Runs.Length);
        Assert.All(state.Runs, run => Assert.Equal("maintenance", run.Skip?.Value));
        clock.Advance(60);
        _ = store.Dispatch();
        Assert.Equal(clock.Now, store.Read().Jobs.Single().Active!.Due);
    }

    [Fact]
    public async Task HistoryRetriesStorageWithoutRedispatchingAndKeepsTheBoundaryAsync()
    {
        var clock = new Clock();
        var store = Create(clock);
        var job = Add(store);
        var archive = new TestArchive(store) { Offline = true };
        using var history = new Logic.History(store, archive, clock, archive);
        await history.InitializeAsync(CancellationToken.None);
        var attempt = store.Dispatch(job.Id)!;
        store.Finish(attempt, new(503, "http", 12));
        using var stop = new CancellationTokenSource();
        var writer = history.DrainAsync(stop.Token);
        Assert.True(history.Status.WriteFailed);
        await history.CleanAsync(CancellationToken.None);
        Assert.True(history.Status.CleanupFailed);
        archive.Offline = false;
        await stop.CancelAsync();
        await writer;
        Assert.Equal(attempt.Id, Assert.Single(archive.Writes));
        Assert.False(history.Status.WriteFailed);
        await history.CleanAsync(CancellationToken.None);
        Assert.False(history.Status.CleanupFailed);
        clock.Now = clock.Now.AddDays(7);
        _ = Assert.Single(store.Read().Runs);
        clock.Now = clock.Now.AddTicks(1);
        Assert.Empty(store.Read().Runs);
        Assert.Null(Assert.Single(store.Read().Jobs).Latest);
    }

    [Fact]
    public async Task CadenceIsIndependentOfBusySlotsAndManualAttemptsAsync()
    {
        var clock = new Clock();
        var store = Create(clock);
        var job = Add(store);
        var start = clock.Now;
        clock.Advance(60);
        _ = store.Dispatch();
        var active = store.Read().Jobs.Single().Active!;
        clock.Advance(60);
        _ = store.Dispatch();
        Assert.Equal("busy", Assert.Single(store.Read().Runs).Skip?.Value);
        clock.Advance(15);
        var attempt = await store.TakeAsync(CancellationToken.None);
        Assert.Equal(active.Id, attempt.Id);
        store.Finish(attempt, new(200, null, 75000));
        store.Finish(attempt, new(500, "http", 1));
        clock.Advance(15);
        Assert.NotNull(store.Dispatch(job.Id));
        Assert.Equal(start.AddSeconds(180), store.Read().Jobs.Single().Next);
        Assert.Equal(2, store.Read().Runs.Length);
    }

    [Fact]
    public async Task RaceAndEditCannotOverwriteAnActiveSnapshotAsync()
    {
        var clock = new Clock();
        var store = Create(clock);
        var job = Add(store);
        clock.Advance(60);
        Parallel.Invoke(() => store.Dispatch(job.Id), () => store.Dispatch());
        var claim = await store.TakeAsync(CancellationToken.None);
        Assert.Null(store.Dispatch(job.Id));
        store.Publish(job.Id, job with
        {
            Revision = new(2),
            Spec = job.Spec with { Enabled = false, Name = new("Changed") }
        });
        store.Finish(claim, new(null, "timeout", 90000));
        var state = store.Read().Jobs.Single();
        Assert.Null(state.Next);
        Assert.Equal("Changed", state.Job.Spec.Name.Value);
        Assert.Equal("Fixture", state.Latest!.Name.Value);
        Assert.Equal(1, state.Streak);
        var manual = store.Dispatch(job.Id)!;
        store.Finish(manual, new(204, null, 20));
        Assert.True(store.Read().Jobs.Single().Latest!.Recovery);
        Assert.Equal(0, store.Read().Jobs.Single().Streak);
    }

    [Fact]
    public void BoundedHistoryPrunesIdleDataAndIncludesRemovedJobs()
    {
        var clock = new Clock();
        var store = Create(clock);
        var job = Add(store);
        var other = Add(store);
        clock.Advance(240);
        _ = store.Dispatch();
        var snapshot = store.Read();
        _ = Assert.Single(snapshot.Jobs, j => j.Active != null);
        Assert.Contains(snapshot.Runs, r => r.Skip?.Value == "capacity");
        Assert.Contains(snapshot.Runs, r => r.Skip?.Value == "delayed");
        Assert.Equal(3, snapshot.Runs.Length);
        Assert.True(snapshot.Coverage > snapshot.Started);
        store.Publish(other.Id, null);
        Assert.Contains(store.Read().Runs, r => r.JobId == other.Id);
        clock.Advance(86401);
        Assert.Empty(store.Read().Runs);
        Assert.NotNull(store.Read().Jobs.Single().Active);
    }

    [Fact]
    public void StatisticsUseCompletionAndSlotTimeWithExclusiveEnd()
    {
        var clock = new Clock();
        var job = Add(Create(clock));
        var now = clock.Now;
        Run Sample(long ms, string? error = null)
        {
            return Run.Create(job, new(Guid.NewGuid()), null, now)
                .Complete(now, new(error == null ? 200 : null, error, ms));
        }

        var skip = Run.Create(job, new(Guid.NewGuid()), now, null, "capacity");
        var period = Period.Select("1h", now.AddHours(1));
        Assert.True(period.Includes(skip));
        Assert.False(period.Includes(skip with { Due = period.To }));
        Assert.Null(Statistics.Measure([]).Rate);
        var stats = Statistics.Measure([Sample(100), Sample(200), Sample(900, "timeout"),
            skip, Sample(10, "cancelled")]);
        Assert.Equal(new Statistics(2, 1, 1, 1, 400, 900), stats);
        Assert.Equal(66.7, stats.Rate);
    }

    [Fact]
    public void ShutdownCancelsQueuedClaimsAndBlocksNewAttempts()
    {
        var clock = new Clock();
        var store = Create(clock);
        var job = Add(store);
        Assert.NotNull(store.Dispatch(job.Id));
        store.StopDispatch();
        Assert.Null(store.Dispatch(job.Id));
        Assert.Null(store.Read().Jobs.Single().Active);
        Assert.Equal("cancelled", Assert.Single(store.Read().Runs).Outcome.Value);
    }

    [Theory]
    [InlineData(10, 8)]
    [InlineData(20, 8)]
    [InlineData(20, 20)]
    public async Task AlignedSitesShareCapacityWithoutLosingCadenceAsync(int sites, int workers)
    {
        var clock = new Clock();
        var store = new Registry(clock, Options.Create(new Limits { Workers = workers }));
        var jobs = Enumerable.Range(0, sites).Select(_ => Add(store, 600).Id).ToArray();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var served = new HashSet<JobId>();
        for (var tick = 1; tick <= 3; tick++)
        {
            clock.Advance(600);
            _ = store.Dispatch();
            _ = store.Dispatch();
            var state = store.Read();
            Assert.Equal(workers, state.Jobs.Count(j => j.Active != null));
            Assert.Equal((sites - workers) * tick, state.Runs.Count(r => r.Skip?.Value == "capacity"));
            Assert.All(state.Jobs, job => Assert.Equal(clock.Now.AddSeconds(600), job.Next));
            for (var worker = 0; worker < workers; worker++)
            {
                var attempt = await store.TakeAsync(limit.Token);
                Assert.Equal(clock.Now, attempt.Due);
                _ = served.Add(attempt.Job.Id);
                store.Finish(attempt, new(200, null, 50));
            }

            Assert.Equal(Math.Min(sites, workers * tick), served.Count);
            Assert.Equal(jobs, store.Read().Jobs.Select(j => j.Job.Id));
        }
    }

    [Fact]
    public async Task ManualStartsKeepPriorityAndRemovalRetiresTheSlotAsync()
    {
        var clock = new Clock();
        var store = Create(clock);
        var first = Add(store);
        var second = Add(store);
        _ = store.Dispatch(first.Id);
        var manual = await store.TakeAsync(CancellationToken.None);
        _ = Assert.Throws<InvalidOperationException>(() => store.Publish(first.Id, null));
        store.Finish(manual, new(200, null, 1));
        clock.Advance(60);
        _ = store.Dispatch();
        var scheduled = await store.TakeAsync(CancellationToken.None);
        Assert.Equal(first.Id, scheduled.Job.Id);
        store.Finish(scheduled, new(200, null, 1));
        store.Publish(first.Id, null);
        store.Finish(scheduled, new(200, null, 1));
        clock.Advance(60);
        _ = store.Dispatch();
        Assert.Equal(second.Id, Assert.Single(store.Read().Jobs).Active!.JobId);
        Assert.DoesNotContain(store.Read().Runs, run => run.Skip?.Value == "capacity" && run.JobId == first.Id);
    }

    [Fact]
    public void StaggerSpreadsTwentyAlignedJobsAndKeepsSubsequentCadence()
    {
        var clock = new Clock();
        var store = new Registry(clock, Options.Create(new Limits { StaggerSeconds = 20 }));
        for (var index = 0; index < 20; index++)
        {
            _ = Add(store, 600);
        }

        var starts = store.Read().Jobs.Select(j => j.Next).Order().ToArray();
        Assert.Equal(20, starts.Distinct().Count());
        Assert.Equal(clock.Now.AddSeconds(600), starts[0]);
        Assert.True(starts[^1] < clock.Now.AddSeconds(1200));
        clock.Advance(600);
        _ = store.Dispatch();
        var active = Assert.Single(store.Read().Jobs, j => j.Active != null);
        Assert.Equal(clock.Now.AddSeconds(600), active.Next);
        clock.Advance(100);
        var health = SchedulerHealth.Inspect(store.Read());
        Assert.False(health.Responsive);
        Assert.Equal(1, health.Stalled);
        Assert.True(health.Overdue > 0);
    }

    [Fact]
    public void ReplacingATargetRetiresOldHealthWithoutDiscardingTheActiveRun()
    {
        var clock = new Clock();
        var store = Create(clock);
        var original = Add(store);
        var job = new Job(original, clock.Now);
        var claim = job.Claim(clock.Now, true, true, clock.Now, _ => { })!;
        _ = job.Finish(claim.Id, new(503, "http", 12), clock.Now);
        var active = job.Claim(clock.Now, true, true, clock.Now, _ => { })!;
        var renamed = original with { Revision = new(2), Spec = original.Spec with { Name = new("Changed") } };
        job.Apply(renamed, clock.Now);
        Assert.Equal(1, job.State.Streak);
        var next = renamed with
        {
            Revision = new(3),
            Spec = renamed.Spec with { Target = new("https://other.example.test/") }
        };
        job.Apply(next, clock.Now);
        Assert.Equal(3, job.State.Job.HealthSince.Value);
        Assert.Null(job.State.Failure);
        Assert.Equal(0, job.State.Streak);
        var late = job.Finish(active.Id, new(200, null, 15), clock.Now)!;
        Assert.False(late.Recovery);
        Assert.Null(job.State.Latest);
        Assert.Null(job.State.Active);
        Assert.Null(job.State.Success);
        var spec = next.Spec;
        Assert.False((next with { Spec = spec with { Portal = new("Other") } }).ContinuesHealth(next));
        Assert.False((next with { Spec = spec with { Timeout = new(7) } }).ContinuesHealth(next));
        var checks = spec.WithRequest(spec.Payload, new ResponseChecks(expectedCode: 204));
        Assert.False((next with { Spec = checks }).ContinuesHealth(next));
        var post = spec.WithRequest(new("POST", null, null), spec.Checks);
        Assert.False((next with { Spec = post }).ContinuesHealth(next));
        Assert.True((next with { Spec = spec with { Interval = new(600) } }).ContinuesHealth(next));
    }

    [Fact]
    public void PreviewSharesLiveStaggeringAndReportsBusyTicksWithoutChangingJobs()
    {
        var clock = new Clock();
        var limits = new Limits();
        var registry = new Registry(clock, Options.Create(limits));
        var jobs = Enumerable.Range(1, 20).Select(_ => Add(registry, 600)).ToArray();
        foreach (var job in jobs)
        {
            registry.Publish(job.Id, job with
            {
                Revision = new(2),
                Spec = job.Spec with { Enabled = false }
            });
        }

        var ids = jobs.Select(j => j.Id).ToArray();
        var snapshot = registry.Read();
        var aligned = CapacityPreview.Estimate(snapshot, limits, ids, null);
        Assert.Equal(20, aligned.Peak);
        Assert.Equal(12, aligned.Missed);
        Assert.Equal(8, aligned.Free);
        Assert.All(registry.Read().Jobs, j => Assert.Null(j.Next));
        var manual = Add(registry, 60);
        Assert.NotNull(registry.Dispatch(manual.Id));
        registry.Publish(manual.Id, manual with
        {
            Revision = new(2),
            Spec = manual.Spec with { Enabled = false }
        });
        var occupied = CapacityPreview.Estimate(registry.Read(), limits, ids, null);
        Assert.Equal(7, occupied.Free);
        Assert.Equal(13, occupied.Missed);
        var portal = jobs[0].Spec.Portal;
        var maintenance = snapshot with { Windows = [new(portal, clock.Now, clock.Now.AddHours(1))] };
        Assert.Equal(0, CapacityPreview.Estimate(maintenance, limits, ids, null).Peak);
        limits = limits with { StaggerSeconds = 20 };
        registry = new Registry(clock, Options.Create(limits));
        foreach (var item in snapshot.Jobs)
        {
            registry.Publish(item.Job.Id, item.Job);
        }
        var spread = CapacityPreview.Estimate(snapshot, limits, ids, null);
        Assert.Equal(0, spread.Missed);
        Assert.Equal(1, spread.Peak);
        foreach (var job in jobs)
        {
            registry.Publish(job.Id, job with { Revision = new(3) });
        }

        Assert.Equal(spread.Starts, registry.Read().Jobs.Where(j => j.Next != null)
            .Select(j => j.Next!.Value).Order());
        clock.Advance(10);
        var edited = CapacityPreview.Estimate(registry.Read(), limits, [ids[0]], jobs[0].Spec);
        Assert.Equal(spread.Starts[0], Assert.Single(edited.Starts));
        _ = Assert.Throws<RejectedException>(() =>
            CapacityPreview.Estimate(registry.Read(), limits, ids, null));
        _ = Assert.Throws<RejectedException>(() =>
            CapacityPreview.Estimate(snapshot, limits, [ids[0], ids[0]], null));
        _ = Assert.Throws<RejectedException>(() =>
            CapacityPreview.Estimate(snapshot, limits, [new(Guid.NewGuid())], null));
        _ = Assert.Throws<InvalidFieldException>(() =>
            CapacityPreview.Estimate(snapshot, limits, [], null));
        _ = Assert.Throws<InvalidFieldException>(() =>
            CapacityPreview.Estimate(snapshot, limits, ids, jobs[0].Spec));
    }

    private static Registry Create(Clock clock) => new(clock,
        Options.Create(new Limits { Workers = 1, History = 3 }));

    private static Definition Add(Registry registry, int seconds = 60)
    {
        var job = new Definition(new(Guid.NewGuid()), new(1),
            new(new("Fixture"), new("Test schedule"), new("https://example.test"),
                new(seconds), new(90), true, new("GET", null, null)));
        registry.Publish(job.Id, job);
        return job;
    }
}
