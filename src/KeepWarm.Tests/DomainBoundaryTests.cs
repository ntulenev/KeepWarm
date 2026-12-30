using KeepWarm.InMemory;
using KeepWarm.Logic;
using KeepWarm.Models;
using KeepWarm.Transport;

using Microsoft.Extensions.Options;

using Xunit;

namespace KeepWarm.Tests;

public sealed class DomainBoundaryTests
{
    [Fact]
    public void RelatedPropertiesCannotBeReplacedIndependently()
    {
        var now = DateTimeOffset.UnixEpoch;
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new HistoryGap(now, now.AddTicks(-1)));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new ScheduleTotals(1, 2, 0));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new ScheduleTotals(-1, 0, 0));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new ScheduleTotals(0, -1, 0));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new ScheduleTotals(1, 0, -1));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new ScheduleTotals(int.MaxValue, 0, 1));
        var name = new JobName("Shop");
        var state = new PublicStatus("paused");
        _ = Assert.Throws<ArgumentException>(() => new PublishedJob(name, default, state, default, []));
        _ = Assert.Throws<ArgumentException>(() => new PublishedJob(name, default, state, new(1, 1),
            [.. new Uptime[PublishedDashboard.HOURS]]));
        _ = Assert.Throws<ArgumentException>(() => new PublishedDashboard(now, [], []));
        Assert.False(typeof(HistoryGap).GetProperty(nameof(HistoryGap.First))!.CanWrite);
        Assert.False(typeof(ScheduleTotals).GetProperty(nameof(ScheduleTotals.Succeeded))!.CanWrite);
        Assert.False(typeof(PublishedJob).GetProperty(nameof(PublishedJob.Chart))!.CanWrite);
    }

    [Theory]
    [InlineData("edit", false, false, true)]
    [InlineData("create", true, true, true)]
    [InlineData("create", false, true, true)]
    [InlineData("create", false, false, false)]
    [InlineData("edit", true, true, false)]
    [InlineData("run", false, false, false)]
    [InlineData("pause", true, true, true)]
    [InlineData("remove", true, true, true)]
    [InlineData("resume", false, false, true)]
    public async Task MalformedCommandsCannotReachStorageOrChangeStateAsync(
        string action, bool hasId, bool hasRevision, bool hasDraft)
    {
        var clock = new Clock();
        var options = Options.Create(new Limits());
        var registry = new Registry(clock, options);
        var storage = new TestStorage();
        using var schedules = new Schedules(registry, storage, new FixturePolicy(), options);
        var current = new Definition(new(Guid.NewGuid()), new(1), Spec());
        registry.Publish(current.Id, current);
        var before = Assert.Single(registry.Read().Jobs);
        var error = await Assert.ThrowsAsync<InvalidFieldException>(async () =>
        {
            var command = Bind(action, hasId ? current.Id : null, hasRevision ? current.Revision : null,
                hasDraft ? Spec() with { Name = new("Changed") } : null);
            _ = await schedules.ExecuteAsync(command, CancellationToken.None);
        });
        Assert.True(error.Field is "action" or "revision");
        Assert.Equal(0, storage.Commits);
        Assert.Equal(before, Assert.Single(registry.Read().Jobs));
        Assert.Empty(registry.Read().Runs);
    }

    [Fact]
    public void ManualRunsRequireARevisionAndAnIdempotencyKey()
    {
        var id = new JobId(Guid.NewGuid());
        var missing = Assert.Throws<RejectedException>(() => Bind("run", id, null, null));
        Assert.Equal("revision_required", missing.Code.Value);
        _ = Assert.Throws<InvalidFieldException>(() => Bind("run", id, new(1), null));
        _ = Assert.Throws<InvalidFieldException>(() => Bind("pause", id, new(1), null, new("retry")));
        _ = Assert.Throws<InvalidFieldException>(() => Bind("pause", default(JobId), new(1), null));
        _ = Assert.Throws<InvalidFieldException>(() => Bind("pause", id, default(Revision), null));
        Assert.Equal(id, Bind("run", id, new(1), null, new("retry")).Id);
    }

    [Fact]
    public void InvalidIdentitiesAndNullCopiesCannotEnterTheRegistry()
    {
        var spec = Spec();
        var id = new JobId(Guid.NewGuid());
        _ = Assert.Throws<ArgumentNullException>(() => spec with { Name = null! });
        _ = Assert.Throws<ArgumentNullException>(() => spec with { Description = null! });
        _ = Assert.Throws<ArgumentNullException>(() => spec with { Target = null! });
        _ = Assert.Throws<ArgumentNullException>(() => spec with { Timeout = null! });
        _ = Assert.Throws<ArgumentNullException>(() => spec with { Interval = null! });
        _ = Assert.Throws<InvalidFieldException>(() => new Revision(-1));
        _ = Assert.Throws<InvalidFieldException>(() => new JobId(Guid.Empty));
        _ = Assert.Throws<InvalidFieldException>(() => new RunId(Guid.Empty));
        _ = Assert.Throws<InvalidFieldException>(() => new Definition(default, new(1), spec));
        _ = Assert.Throws<InvalidFieldException>(() => new Definition(id, default, spec));
        var job = new Definition(id, new(1), spec);
        _ = Assert.Throws<InvalidFieldException>(() => job with { Revision = default });
        _ = Assert.Throws<ArgumentNullException>(() => job with { Spec = null! });
    }

    [Fact]
    public void ChartsLookupsAndEmptyRetentionIntersectionsHaveDifferentBounds()
    {
        var from = DateTimeOffset.UnixEpoch;
        var end = from.AddHours(1);
        _ = Assert.Throws<InvalidFieldException>(() => new Period(from, end, TimeSpan.Zero));
        _ = Assert.Throws<InvalidFieldException>(() => new Period(end, from, TimeSpan.FromMinutes(1)));
        _ = Assert.Throws<InvalidFieldException>(() => new Period(from, end, TimeSpan.FromMilliseconds(1)));
        _ = Assert.Throws<InvalidFieldException>(() => new Period(from, end, TimeSpan.FromSeconds(1)));
        _ = Assert.Throws<InvalidFieldException>(() => new Period(from, end.AddYears(2), TimeSpan.FromDays(10)));
        var empty = Period.Select("1h", end).RetainedFrom(end.AddDays(1));
        Assert.Equal(end, empty.From);
        Assert.Equal(end, empty.To);
        var now = end.AddYears(2);
        var lookup = new RunQuery(null, null, null, null, null, null, null).Filter(now, runId: Guid.NewGuid());
        Assert.Equal(from, lookup.Period.From);
        _ = Assert.Throws<InvalidFieldException>(() =>
            new HistoryFilter(lookup.Period, null, null, null, null, null, null, null));
    }

    [Fact]
    public void ConfirmationIsExactAndNamesStayOutOfDiagnosticOutput()
    {
        var name = new JobName("Shop");
        Assert.True(new NameProof("Shop").Matches(name));
        Assert.False(new NameProof(" Shop ").Matches(name));
        Assert.False(new NameProof("shop").Matches(name));
        Assert.False(new NameProof(new string('x', 100500)).Matches(name));
        Assert.DoesNotContain("Shop", new NameProof("Shop").ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void CopiesCannotIntroduceNegativeMissCountsOrEmptyRunIds()
    {
        var now = DateTimeOffset.UnixEpoch;
        var evidence = new ScheduleEvidence(new(Guid.NewGuid()), now, new("success"), null, now, now, 0);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => evidence with { Missed = -1 });
        _ = Assert.Throws<ArgumentNullException>(() => evidence with { Outcome = null! });
        var job = new Definition(new(Guid.NewGuid()), new(1), Spec());
        _ = Assert.Throws<InvalidFieldException>(() => Run.Create(job, default, now, now));
    }

    private static Change Bind(string action, JobId? id, Revision? expected, JobSpec? draft,
        IdempotencyKey? key = null) =>
        new(new(action), id, expected, draft, new("agent:operator"),
            new(new string('F', 64)), key, null, null, AuditActor.System);

    private static JobSpec Spec() => new(new("First"), new("Test"), new("http://127.0.0.1/"),
        new(600), new(5), false, new("GET", null, null));
}
