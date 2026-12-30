using KeepWarm.Models;
using KeepWarm.Transport;

using Xunit;

namespace KeepWarm.Tests;

public sealed class InvariantTests
{
    [Fact]
    public void RequestAndRetriesCanOnlyChangeTogether()
    {
        var spec = new JobSpec(new("Probe"), new("Test schedule"),
            new("https://example.test/"), new(600), new(10), true,
            new("GET", null, null), Checks: new(retries: 2));
        var write = new Payload("POST", null, null);
        Assert.False(typeof(JobSpec).GetProperty(nameof(JobSpec.Payload))!.CanWrite);
        Assert.False(typeof(JobSpec).GetProperty(nameof(JobSpec.Checks))!.CanWrite);
        _ = Assert.Throws<InvalidFieldException>(() =>
            spec.WithRequest(write, spec.Checks));
        _ = Assert.Throws<InvalidFieldException>(() => new JobSpec(spec.Name,
            spec.Description, spec.Target, spec.Interval, spec.Timeout, false,
            write, Checks: spec.Checks));
        var paused = spec with { Enabled = false };
        Assert.Equal(2, paused.Checks.Retries);
        var updated = paused.WithRequest(write, new());
        Assert.False(updated.Enabled);
        Assert.Equal("POST", updated.Payload.Method.Value);
        Assert.Equal(0, updated.Checks.Retries);
        Assert.Equal("GET", spec.Payload.Method.Value);
    }

    [Fact]
    public void PortalLabelsAreCanonicalAndCaseSensitive()
    {
        Assert.Equal(default, new PortalName(" Ungrouped "));
        Assert.Equal("Ungrouped", new PortalName(null).Value);
        Assert.Null(PortalName.Filter(" "));
        Assert.Equal(new PortalName("Shop"), PortalName.Filter(" Shop "));
        Assert.NotEqual(new PortalName("shop"), new PortalName("Shop"));
        _ = Assert.Throws<InvalidFieldException>(() => new PortalName(new string('x', 81)));
        _ = Assert.Throws<InvalidFieldException>(() => new PortalName("two\nlines"));
    }

    [Fact]
    public void MaintenanceHasPositiveDurationAtDatabasePrecision()
    {
        var offset = DateTimeOffset.UnixEpoch.ToOffset(TimeSpan.FromHours(2)).AddTicks(1);
        _ = Assert.Throws<InvalidFieldException>(() => new Maintenance(default, offset, offset.AddTicks(1)));
        _ = Assert.Throws<InvalidFieldException>(() => new Maintenance(default, offset, offset.AddMinutes(-1)));
        var window = new Maintenance(new("Shop"), offset, offset.AddMinutes(5));
        Assert.Equal(TimeSpan.Zero, window.Starts.Offset);
        Assert.True(window.Includes(DateTimeOffset.UnixEpoch));
        Assert.False(window.Includes(window.Ends));
    }

    [Fact]
    public void ValuesCompareByMeaningAndRejectEmbeddedNul()
    {
        Assert.Equal(new JobName("Shop"), new JobName(" Shop "));
        Assert.Equal(new Purpose("Check"), new Purpose("Check "));
        Assert.Equal(new ScheduleInterval(10), new ScheduleInterval(10));
        Assert.Equal(new RequestTimeout(1), new RequestTimeout(1));
        _ = Assert.Throws<InvalidFieldException>(() => new JobName("A\0B"));
        _ = Assert.Throws<InvalidFieldException>(() => new Purpose("A\0B"));
        _ = Assert.Throws<InvalidFieldException>(() => new Payload("POST", "A\0B", "text/plain"));
    }

    [Theory]
    [InlineData(9, 1)]
    [InlineData(86401, 120)]
    [InlineData(10, 0)]
    [InlineData(86400, 121)]
    public void DraftCannotBypassTimingLimits(int interval, int timeout)
    {
        var draft = new Draft("Name", "Purpose", "https://fixture.invalid", "GET",
            interval, timeout, true, null, null);
        _ = Assert.Throws<InvalidFieldException>(draft.Parse);
    }

    [Theory]
    [InlineData("outcome", "typo", null, null, null)]
    [InlineData("trigger", null, "typo", null, null)]
    [InlineData("code", null, null, 99, null)]
    [InlineData("code", null, null, 600, null)]
    [InlineData("cursor", null, null, null, "invalid")]
    [InlineData("cursor", null, null, null, "-1.00000000-0000-0000-0000-000000000000")]
    public void InvalidFiltersFailBeforeStorage(string field, string? outcome, string? trigger,
        int? code, string? cursor)
    {
        var query = new RunQuery(null, null, null, outcome, trigger, code, cursor);
        Assert.Equal(field, Assert.Throws<InvalidFieldException>(() =>
            query.Filter(DateTimeOffset.UnixEpoch)).Field);
    }

    [Fact]
    public void PresetsAndCustomRangesRemainBounded()
    {
        var now = DateTimeOffset.UnixEpoch;
        _ = Assert.Throws<InvalidFieldException>(() => Period.Select("1h", DateTimeOffset.MinValue));
        _ = Assert.Throws<InvalidFieldException>(() => Period.Select("bad", now));
        _ = Assert.Throws<InvalidFieldException>(() => Period.Custom(now, now));
        _ = Assert.Throws<InvalidFieldException>(() => Period.Custom(now.AddDays(-366), now));
        Assert.Equal(TimeSpan.FromDays(7), now - Period.Select("7d", now).From);
        Assert.Equal(TimeSpan.FromMinutes(5), Period.Select("6h", now).Step);
        Assert.Equal(TimeSpan.FromMinutes(15), Period.Select("24h", now).Step);
        var custom = Period.Custom(now, now.AddDays(365));
        Assert.True((custom.To - custom.From) / custom.Step <= 168);
    }

    [Fact]
    public void RetentionNeverRevealsExpiredRecords()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(30);
        _ = Assert.Throws<InvalidFieldException>(() => new Retention(new(0), now, now));
        _ = Assert.Throws<InvalidFieldException>(() => new Retention(new(366), now, now));
        var policy = new Retention(new(7), DateTimeOffset.UnixEpoch, now.AddDays(-5));
        Assert.Equal(now.AddDays(-5), policy.Boundary(new(30), now));
        Assert.Equal(now.AddDays(-2), policy.Boundary(new(2), now));
        Assert.Equal(now.AddDays(-4), policy.Cutoff(now.AddDays(3)));
    }
}
