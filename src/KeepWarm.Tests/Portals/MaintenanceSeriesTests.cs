using KeepWarm.InMemory;
using KeepWarm.Logic;
using KeepWarm.Models;
using KeepWarm.Transport;

using Microsoft.Extensions.Options;

using Xunit;

namespace KeepWarm.Tests;

public sealed class MaintenanceSeriesTests
{
    [Fact]
    public void WeeklyStartsHandleBothDstTransitionsUsingElapsedTime()
    {
        var rule = new SeriesChange("Shop", "weekly", "02:30", "Europe/Berlin", 60, true, ["sunday"]).Parse();
        var spring = new DateTimeOffset(2026, 3, 29, 0, 0, 0, TimeSpan.Zero);
        var next = rule.Upcoming(spring);
        Assert.Equal(5, next.Length);
        Assert.Equal(spring.AddDays(7).AddMinutes(30), next[0].Starts);
        Assert.False(rule.Includes(spring.AddHours(1)));
        var autumn = new DateTimeOffset(2026, 10, 25, 0, 0, 0, TimeSpan.Zero);
        var repeated = rule.Upcoming(autumn);
        Assert.Equal(autumn.AddMinutes(30), repeated[0].Starts);
        Assert.Equal(autumn.AddMinutes(90), repeated[0].Ends);
        Assert.True(rule.Includes(repeated[0].Starts));
        Assert.False(rule.Includes(repeated[0].Ends));
        Assert.Equal(autumn.AddDays(7).AddMinutes(90), repeated[1].Starts);
    }

    [Fact]
    public void LongSpringWindowCanCoverPartsOfThreeLocalDates()
    {
        var rule = new SeriesChange("Shop", "weekly", "23:50", "Europe/Berlin", 1439, true, ["Saturday"]).Parse();
        var monday = new DateTimeOffset(2026, 3, 30, 0, 15, 0, TimeSpan.FromHours(2));
        Assert.True(rule.Includes(monday));
        var active = rule.CurrentOrNext(monday);
        Assert.NotNull(active);
        Assert.Equal(monday.AddMinutes(34), active.Ends);
        Assert.False(rule.Includes(active.Ends));
    }

    [Fact]
    public void CrossMidnightRuleUsesPreviousDayAndOnlySkipsTheReviewedStart()
    {
        var now = DateTimeOffset.UnixEpoch;
        var rule = new SeriesChange("Shop", "daily", "23:55", "UTC", 15, true, Announce: true).Parse();
        var first = rule.Upcoming(now)[0];
        Assert.Equal(first, rule.CurrentOrNext(now.AddDays(1)));
        Assert.True(rule.Includes(now.AddDays(1)));
        Assert.False(rule.Includes(first.Ends));
        Assert.True(first.Announce);
        _ = Assert.Throws<RejectedException>(() => rule.SkipNext(now, first.Starts.AddDays(1)));
        _ = Assert.Throws<RejectedException>(() => rule.SkipNext(first.Starts, first.Starts));
        var skipped = rule.SkipNext(now, first.Starts);
        Assert.Equal(2, skipped.Revision.Value);
        Assert.False(skipped.Includes(first.Starts));
        Assert.Equal(first.Starts.AddDays(-1), skipped.CurrentOrNext(now)!.Starts);
        Assert.Equal(first.Starts.AddDays(1), skipped.CurrentOrNext(now.AddMinutes(10))!.Starts);
        _ = Assert.Throws<RejectedException>(() => skipped.SkipNext(now, first.Starts.AddDays(1)));
        Assert.True(skipped.Includes(first.Starts.AddDays(1)));
        var off = new SeriesChange("Shop", "daily", "23:55", "UTC", 15, false).Parse();
        Assert.Null(off.CurrentOrNext(now));
        Assert.False(off.Includes(first.Starts));
        Assert.Equal(5, off.Upcoming(now).Length);
        _ = Assert.Throws<RejectedException>(() => off.SkipNext(now, first.Starts));
    }

    [Fact]
    public void MalformedCivilSchedulesFailBeforePersistence()
    {
        var rule = new SeriesChange("Shop", "daily", "05:00", "UTC", 30, true);
        SeriesChange[] invalid =
        [
            rule with { Portal = " " }, rule with { Enabled = null }, rule with { Revision = 0 },
            rule with { Revision = long.MaxValue }, rule with { DurationMinutes = 0 },
            rule with { DurationMinutes = 1440 }, rule with { Zone = "missing/zone" },
            rule with { Zone = null }, rule with { LocalTime = "24:00" }, rule with { Frequency = "monthly" },
            rule with { Days = ["Sunday"] }, rule with { Frequency = "weekly", Days = [] },
            rule with { Frequency = "weekly", Days = ["Sunday", "sunday"] },
            rule with { Frequency = "weekly", Days = ["1"] }
        ];
        Assert.All(invalid, input => Assert.Throws<InvalidFieldException>(() => input.Parse()));
        _ = Assert.Throws<InvalidFieldException>(() => new SeriesSkip(null, 1, DateTimeOffset.UnixEpoch).Target());
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new MaintenanceNotice(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public async Task CalendarSuppressesScheduledSlotsButAllowsManualRunsAndResumesOnCadenceAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var clock = new Clock();
        var registry = new Registry(clock, Options.Create(new Limits()));
        var job = new Definition(new(Guid.NewGuid()), new(1), new(new("Fixture"), new("Test schedule"),
            new("https://example.test/"), new(60), new(10), true, new("GET", null, null), new("Shop")));
        var token = deadline.Token;
        var actor = AuditActor.System;
        var portal = job.Spec.Portal;
        var rule = new SeriesChange("Shop", "daily", "00:00", "UTC", 2, true).Parse();
        using var settings = new PortalSettings(registry, new TestArchive(registry), Options.Create(new AlertDelivery()));
        _ = await Assert.ThrowsAsync<RejectedException>(() => settings.SaveSeriesAsync(rule, actor, token));
        var disabled = new SeriesChange("Shop", "daily", "00:00", "UTC", 2, false).Parse();
        _ = await Assert.ThrowsAsync<RejectedException>(() => settings.SaveSeriesAsync(disabled, actor, token));
        registry.Publish(job.Id, job, clock.Now);
        await settings.SaveSeriesAsync(rule, actor, token);
        _ = await Assert.ThrowsAsync<RejectedException>(() => settings.SaveSeriesAsync(rule, actor, token));
        var state = registry.Read();
        Assert.Equal(portal, Assert.Single(registry.ActiveSeries()));
        Assert.Null(state.NextWindow(portal, true));
        Assert.Equal(clock.Now, state.NextWindow(portal)!.Starts);
        Assert.Equal("maintenance", WarmingStatus.Inspect(state.Jobs[0], state, null, true).State.Value);
        _ = registry.Dispatch();
        Assert.Equal("maintenance", (await registry.DequeueAsync(token)).Skip!.Value);
        Assert.NotNull(registry.Dispatch(job.Id));
        registry.Finish(await registry.TakeAsync(token), new(503, "http", 12));
        Assert.True((await registry.DequeueAsync(token)).InMaintenance);
        clock.Advance(120);
        Assert.Empty(registry.ActiveSeries());
        _ = registry.Dispatch();
        Assert.Equal("maintenance", (await registry.DequeueAsync(token)).Skip!.Value);
        var due = await registry.TakeAsync(token);
        Assert.Equal(clock.Now, due.Due);
        registry.Finish(due, new(200, null, 12));
        Assert.False((await registry.DequeueAsync(token)).InMaintenance);
        var start = rule.Upcoming(clock.Now)[0].Starts;
        await settings.SkipNextAsync(portal, rule.Revision, start, actor, token);
        _ = await Assert.ThrowsAsync<RejectedException>(() => settings.SkipNextAsync(portal, rule.Revision, start, actor, token));
        Assert.Equal(start, Assert.Single(registry.Read().Series).Skipped);
    }
}
