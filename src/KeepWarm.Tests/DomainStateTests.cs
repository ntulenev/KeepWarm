using KeepWarm.Models;

using Xunit;

namespace KeepWarm.Tests;

public sealed class DomainStateTests
{
    [Fact]
    public void IncompleteResponsesAndReversedCompletionsCannotSucceed()
    {
        _ = Assert.Throws<InvalidFieldException>(() => new Result(null, null, 1));
        var active = Run.Create(CreateDefinition(), new(Guid.NewGuid()), null, _now);
        _ = Assert.Throws<InvalidFieldException>(() =>
            active.Complete(_now.AddTicks(-1), new(200, null, 0)));
        Assert.Equal("failure", active.Complete(_now, new(null, "timeout", 1)).Outcome.Value);
        Assert.Equal("success", active.Complete(_now, new(404, null, 1)).Outcome.Value);
    }

    [Fact]
    public void HistoryRejectsEmptyIdentifiersAndInvalidCounts()
    {
        var period = Period.Lookup(_now);
        var id = new RunId(Guid.NewGuid());
        _ = Assert.Throws<InvalidFieldException>(() =>
            new HistoryFilter(period, null, default(RunId), null, null, null, null, null));
        var valid = new HistoryFilter(period, null, id, null, null, null, null, null);
        _ = Assert.Throws<InvalidFieldException>(() => valid with { Job = default(JobId) });
        _ = Assert.Throws<InvalidFieldException>(() => valid with { MinRevision = default(Revision) });
        _ = Assert.Throws<InvalidFieldException>(() =>
            new HistoryFilter(period, null, id, null, null, null, _now, default(RunId)));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() =>
            new Statistics(-1, 0, 0, 0, null, null));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() =>
            new Statistics(1, 0, 0, 0, double.NaN, 1));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() =>
            new RunTotals(Statistics.Measure([]), -1, new(0, 0, 0)));
        Assert.False(typeof(RunTotals).GetProperty(nameof(RunTotals.Scheduled))!.CanWrite);
    }

    [Fact]
    public void VersionBoundsAndRestoredHealthMustDescribeTheSameTarget()
    {
        var current = CreateDefinition();
        var later = new Definition(current.Id, new(2), current.Spec with
        {
            Target = new("https://other.invalid/")
        });
        _ = Assert.Throws<InvalidFieldException>(() => later with { Revision = new(1) });
        _ = Assert.Throws<InvalidFieldException>(() => later with { CadenceSince = new(3) });
        _ = Assert.Throws<InvalidFieldException>(() => later with { HealthSince = new(3) });
        var job = new Job(later, _now);
        var stale = Run.Create(current, new(Guid.NewGuid()), null, _now).Complete(_now, new(503, "http", 1));
        var history = new Health(current.Id, stale, null, _now, [_now.UtcTicks]);
        _ = Assert.Throws<ArgumentException>(() => job.Restore(history));
        var active = Run.Create(later, new(Guid.NewGuid()), null, _now);
        _ = Assert.Throws<ArgumentException>(() => job.Restore(new(current.Id, active, null, _now, [_now.UtcTicks])));
        var failed = active.Complete(_now, stale.Result!);
        var valid = new Health(current.Id, failed, null, _now, [_now.UtcTicks]);
        _ = Assert.Throws<ArgumentException>(() =>
            job.Restore(new(current.Id, failed, null, _now, [_now.UtcTicks, _now.UtcTicks - 1])));
        Assert.Null(job.State.Latest);
        job.Restore(valid);
        Assert.Equal(1, job.State.Streak);
    }

    [Fact]
    public void RestoredHealthRequiresMatchingTimesAndAnOrderedStreak()
    {
        var job = CreateDefinition();
        var run = Run.Create(job, new(Guid.NewGuid()), null, _now);
        var ok = run.Complete(_now, new(200, null, 2));
        var error = run.Complete(_now, new(503, "http", 1));
        var before = _now.AddSeconds(-1);
        _ = Assert.Throws<ArgumentException>(() => new Health(job.Id, ok, null, _now, [_now.UtcTicks]));
        _ = Assert.Throws<ArgumentException>(() => new Health(job.Id, ok, _now, _now, [_now.UtcTicks]));
        _ = Assert.Throws<ArgumentException>(() => new Health(job.Id, ok, before, null, []));
        _ = Assert.Throws<ArgumentException>(() => new Health(job.Id, error, null, _now, []));
        _ = Assert.Throws<ArgumentException>(() => new Health(job.Id, error, null, before, [_now.UtcTicks]));
        _ = Assert.Throws<ArgumentException>(() => new Health(job.Id, error, null, _now,
            [_now.UtcTicks, before.UtcTicks, _now.UtcTicks]));
        _ = Assert.Throws<ArgumentException>(() => new Health(job.Id, error, _now, _now,
            [before.UtcTicks, _now.UtcTicks]));
        var valid = new Health(job.Id, error, before, _now, [_now.UtcTicks]);
        Assert.Equal(valid, valid with { });
        Assert.All(typeof(Health).GetProperties(), p => Assert.False(p.CanWrite));
    }

    [Fact]
    public void ReportTotalsReconcileTriggersOutcomesAndLatency()
    {
        var success = new Statistics(1, 0, 0, 0, 10, 10);
        Assert.Equal(100, success.Rate);
        Assert.Null(new Statistics(0, 0, 2, 1, null, null).Rate);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new Statistics(1, 0, 0, 0, 10, null));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new Statistics(0, 0, 0, 1, 10, 10));
        _ = Assert.Throws<ArgumentException>(() => new RunTotals(Statistics.Measure([]), 5, new(7, 0, 0)));
        _ = Assert.Throws<ArgumentException>(() => new RunTotals(success, 0, new(1, 0, 0)));
        _ = Assert.Throws<ArgumentException>(() => new RunTotals(success, 0, new(1, 1, 1)));
        var totals = new RunTotals(success, 0, new(1, 1, 0));
        Assert.Equal(totals, totals with { });
        Assert.All(typeof(RunTotals).GetProperties(), p => Assert.False(p.CanWrite));
        Assert.All(typeof(Statistics).GetProperties(), p => Assert.False(p.CanWrite));
    }

    [Fact]
    public void SkipsMustMatchAnActualOccurrenceInAPersistableZone()
    {
        static MaintenanceSeries Rule(TimeZoneInfo zone, DateTimeOffset? skip)
        {
            return new(new("Shop"), new(1), zone, new(0, 0), [_now.DayOfWeek],
                TimeSpan.FromMinutes(10), true, false, skip);
        }
        _ = Assert.Throws<InvalidFieldException>(() => Rule(TimeZoneInfo.Utc, _now.AddDays(1)));
        _ = Assert.Throws<InvalidFieldException>(() => Rule(
            TimeZoneInfo.CreateCustomTimeZone("Custom-only", TimeSpan.Zero, "A", "B"), null));
        Assert.False(Rule(TimeZoneInfo.Utc, _now).Includes(_now));
    }

    [Fact]
    public void SuccessorPreservesMetadataOnlyEditsAndResetsChangedTargets()
    {
        var original = CreateDefinition().Spec;
        var created = Definition.Schedule(null, original, _now, [], 0);
        var view = new Job(created, _now).State;
        var later = _now.AddSeconds(5);
        var renamed = Definition.Schedule(view,
            original with { Name = new("Changed") }, later, [view], 0);
        Assert.Equal(created.FirstExpected, renamed.FirstExpected);
        Assert.Equal(created.HealthSince, renamed.HealthSince);
        Assert.Null(renamed.InitialDue);
        var changed = Definition.Schedule(view,
            original with { Target = new("https://changed.invalid/") }, later, [view], 0);
        Assert.Equal(changed.Revision, changed.HealthSince);
        Assert.Equal(changed.Revision, changed.CadenceSince);
        Assert.Equal(later.AddSeconds(original.Interval.Seconds), changed.InitialDue);
        Assert.False(Assert.Single(SchedulePolicy.Import([], 1, [original])).Spec.Enabled);
        _ = Assert.Throws<InvalidFieldException>(() =>
            SchedulePolicy.Import([view], 2, [original with { Name = new("TEST") }]));
    }

    [Fact]
    public void ConfirmationDistinguishesCallingDeleteFromRemovingASchedule()
    {
        var spec = CreateDefinition().Spec.WithRequest(new("DELETE", null, null), new());
        var paused = spec with { Enabled = false };
        Assert.False(ConfirmationRequirement.For(new("create"), paused).Required);
        var remove = ConfirmationRequirement.For(new("remove"), paused);
        Assert.True(remove.Required);
        Assert.Null(remove.Name);
        var run = ConfirmationRequirement.For(new("run"), paused);
        Assert.True(run.Required);
        Assert.Equal(spec.Name, run.Name);
        _ = Assert.Throws<InvalidFieldException>(() => run.Validate(new("test")));
        run.Validate(new(spec.Name.Value));
    }

    [Fact]
    public void ShorteningHistoryRequiresApprovalOfTheCurrentPolicy()
    {
        var current = new Retention(new(7), _now, _now);
        var later = _now.AddDays(10);
        var stale = Assert.Throws<RejectedException>(() =>
            current.ChangeBoundary(new(3), new(6), true, later));
        Assert.Equal(RejectionCode.Stale, stale.Code);
        var rejected = Assert.Throws<RejectedException>(() =>
            current.ChangeBoundary(new(3), current.Days, false, later));
        Assert.Equal(RejectionCode.ConfirmRetention, rejected.Code);
        Assert.Equal(later.AddDays(-3), current.ChangeBoundary(new(3), current.Days, true, later));
        Assert.Equal(later.AddDays(-7), current.ChangeBoundary(new(8), current.Days, false, later));
        _ = Assert.Throws<InvalidFieldException>(() => Revision.Next(new(long.MaxValue)));
    }

    private static Definition CreateDefinition() => new(new(Guid.NewGuid()), new(1),
        new(new("Test"), new("Sample"), new("https://example.test/"), new(600),
            new(10), true, new("GET", null, null)));

    private static readonly DateTimeOffset _now = DateTimeOffset.UnixEpoch;
}
