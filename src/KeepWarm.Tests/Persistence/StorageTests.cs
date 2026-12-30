using KeepWarm.InMemory;
using KeepWarm.Models;
using KeepWarm.Persistence;
using KeepWarm.Transport;

using Microsoft.Extensions.Options;

using Xunit;

namespace KeepWarm.Tests;

public sealed class StorageTests
{
    [PostgresFact]
    public async Task EscapedHistoryAddressSurvivesReloadWithoutQueryAsync()
    {
        await using var pool = await LocalDatabase.CreatePoolAsync();
        var storage = new Postgres(pool);
        var token = CancellationToken.None;
        _ = await storage.LoadAsync(token);
        var job = Definition();
        var target = new RequestTarget("https://example.test/" + new string('界', 2000) + "?query");
        job = job with { Spec = job.Spec with { Target = target } };
        Assert.True(await storage.CommitAsync(null, job, AuditActor.System, new("create"), token));
        var restored = Assert.Single(await storage.LoadAsync(token));
        var archive = new Archive(pool);
        var end = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        await archive.AppendAsync([Event(restored, end.AddMinutes(-1), 5)], token);
        var query = new RunQuery(job.Id.Value, null, end, null, null, null, null);
        var run = Assert.Single(await archive.PageAsync(query.Filter(end), token));
        Assert.Equal(target.Safe, run.Url.Value);
        Assert.DoesNotContain("query", run.Url.Value);
    }

    [PostgresFact]
    public async Task OnlyCommittedVersionsProduceAuditEntriesAsync()
    {
        await using var pool = await LocalDatabase.CreatePoolAsync();
        var storage = new Postgres(pool);
        var job = Definition();
        var token = CancellationToken.None;
        Assert.Empty(await storage.LoadAsync(token));
        Assert.True(await storage.CommitAsync(null, job, new("admin:alice"), new("create"), token));
        Assert.False(await storage.CommitAsync(null, job, new("admin:alice"), new("create"), token));
        var loaded = Assert.Single(await storage.LoadAsync(token));
        Assert.Equal(job, loaded);
        var paused = job with { Revision = new(2), Spec = job.Spec with { Enabled = false } };
        Assert.True(await storage.CommitAsync(loaded, paused, new("agent:robot"), new("pause"), token));
        Assert.False(await storage.CommitAsync(loaded, null, new("admin:alice"), new("remove"), token));
        Assert.True(await storage.CommitAsync(paused, null, new("admin:alice"), new("remove"), token));
        var changes = await storage.ChangesAsync(null, token);
        Assert.Equal(["remove", "pause", "create"], changes.Select(c => c.Action.Value));
        Assert.Equal("agent:robot", changes[1].Actor.Value);
        var prior = Assert.Single(await storage.ChangesAsync(changes[1].Sequence, token));
        Assert.Equal(job.Id, prior.JobId);
        Assert.Empty(await storage.LoadAsync(token));
    }

    [PostgresFact]
    public async Task ExactCutoffPagingAndReplayAreConsistentAsync()
    {
        await using var pool = await LocalDatabase.CreatePoolAsync();
        var storage = new Postgres(pool);
        var job = Definition();
        var token = CancellationToken.None;
        _ = await storage.LoadAsync(token);
        _ = await storage.CommitAsync(null, job, new("admin:alice"), new("create"), token);
        var archive = new Archive(pool);
        await archive.ProbeAsync(token);
        var end = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        var cutoff = end.AddDays(-2);
        var failure = Event(job, cutoff, 400, "http");
        var success = Event(job, cutoff.AddMicroseconds(-1), 200);
        var skipped = Run.Create(job, new(Guid.NewGuid()), cutoff.AddMinutes(2), null, "busy");
        await archive.AppendAsync([success, failure, skipped, failure], token);
        Assert.Equal(1, await archive.CountAsync(cutoff, token));
        var saved = await archive.ChangeAsync(new(2), new(7), cutoff, AuditActor.System, token);
        Assert.Equal(saved, await archive.PolicyAsync(token));
        _ = await Assert.ThrowsAsync<RejectedException>(() => archive.ChangeAsync(new(3), new(7), cutoff, AuditActor.System, token));
        Assert.Equal(1, await archive.PurgeAsync(cutoff, token));
        Assert.Equal(0, await archive.PurgeAsync(cutoff, token));
        var health = Assert.Single(await archive.RestoreAsync(cutoff, token));
        Assert.Equal(failure, health.Latest);
        Assert.Equal(cutoff.UtcTicks, Assert.Single(health.FailureTicks));
        var query = new RunQuery(job.Id.Value, cutoff, end, "failure", "manual", 503, null, "Shop");
        Assert.Equal(failure, Assert.Single(await archive.PageAsync(query.Filter(end), token)));
        var older = query with { Cursor = $"{failure.Time.UtcTicks}.{failure.Id.Value}" };
        Assert.Empty(await archive.PageAsync(older.Filter(end), token));
        var all = new RunQuery(null, cutoff, end, null, null, null, null).Filter(end);
        var report = await archive.MeasureAsync(all, cutoff, [job.Id], token);
        Assert.Equal(Statistics.Measure([failure, skipped]), report.Summary.Statistics);
        Assert.Equal(1, report.Summary.Manual);
        Assert.Equal(0, report.Summary.Scheduled);
        Assert.Equal(2, report.Activity.Marks.Length);
        Assert.Equal(1, report.Buckets.Sum(b => b.Skipped));
    }

    [PostgresFact]
    public async Task ReportingViewsAgreeOnCountsPercentilesAndUtcBucketsAsync()
    {
        await using var pool = await LocalDatabase.CreatePoolAsync();
        var token = CancellationToken.None;
        _ = await new Postgres(pool).LoadAsync(token);
        var archive = new Archive(pool);
        var job = Definition();
        var end = DateTimeOffset.FromUnixTimeSeconds(1800000001);
        var filter = new RunQuery(null, null, null, null, null, null, null, "Shop").Filter(end, "7d");
        var cutoff = filter.Period.From;
        var samples = Enumerable.Range(1, 120)
            .Select(i => Event(job, cutoff.AddMinutes(i * 10), i, i % 10 == 0 ? "http" : null))
            .ToArray();
        var cancelled = Event(job, end.AddMinutes(-2), 9000, "cancelled");
        var scheduled = Event(job, cutoff, 9999) with { Due = cutoff.AddSeconds(-10) };
        var skip = Run.Create(job, new(Guid.NewGuid()), end.AddSeconds(-10), null, "capacity");
        Run[] expected = [.. samples, cancelled, scheduled, skip];
        var other = Event(job, end.AddMinutes(-1), 42) with { Portal = new("Other") };
        await archive.AppendAsync([.. expected, other, Event(job, end, 13)], token);
        var report = await archive.MeasureAsync(filter, cutoff, [job.Id], token);
        var totals = await archive.TotalsAsync(filter, token);
        Assert.Equal(Statistics.Measure(expected), totals.Statistics);
        Assert.Equal(totals.Statistics, report.Summary.Statistics);
        var all = filter with { Portal = null };
        var portals = await archive.PortalsAsync(all, token);
        Assert.Equal(2, portals.Count);
        Assert.Equal(totals.Statistics, portals[new("Shop")]);
        Assert.Equal(Statistics.Measure([other]), portals[new("Other")]);
        var empty = await archive.PortalsAsync(all with { Portal = new PortalName("Missing") }, token);
        Assert.Empty(empty);
        Assert.Equal(121, totals.Manual);
        Assert.Equal(1, totals.Scheduled);
        Assert.Equal(totals.Statistics.Success, report.Buckets.Sum(b => b.Success));
        Assert.Equal(totals.Statistics.Failed, report.Buckets.Sum(b => b.Failed));
        Assert.Equal(1, report.Buckets.Sum(b => b.Skipped));
        var catalogue = await archive.ActivityAsync(filter, [job.Id], token);
        Assert.Equal(JobActivity.LIMIT, catalogue.Marks.Length);
        Assert.Equal(report.Activity.Marks.ToArray(), catalogue.Marks.ToArray());
        var first = await archive.BrowseAsync(filter, cutoff, token);
        Assert.Equal(HistoryFilter.LIMIT + 1, first.Rows.Length);
        Assert.Equal(["Shop", "Other"], first.Choices.Select(c => c.Portal.Value));
        Assert.Equal(totals.Manual, first.Manual);
        Assert.Equal(totals.Scheduled, first.Scheduled);
        var cursor = first.Rows[HistoryFilter.LIMIT - 1];
        var next = new RunQuery(null, cutoff, end, null, null, null,
            $"{cursor.Time.UtcTicks}.{cursor.Id.Value}", "Shop").Filter(end);
        var second = await archive.BrowseAsync(next, cutoff, token);
        Assert.Equal(first.Rows[^1], second.Rows[0]);
        Assert.Equal(23, second.Rows.Length);
        Assert.Equal(first.Choices.ToArray(), second.Choices.ToArray());
        Assert.Equal(first.Manual, second.Manual);
        Assert.Equal(first.Scheduled, second.Scheduled);
    }

    [PostgresFact]
    public async Task MissingMarksAndEmptyPagesPreserveRangeAndHealthAsync()
    {
        await using var pool = await LocalDatabase.CreatePoolAsync();
        var token = CancellationToken.None;
        _ = await new Postgres(pool).LoadAsync(token);
        var archive = new Archive(pool);
        var job = Definition();
        var end = DateTimeOffset.FromUnixTimeSeconds(1800000000);
        var cutoff = end.AddDays(-7);
        var filter = new RunQuery(null, null, null, "success", null, 200, null, "Shop").Filter(end);
        var empty = await archive.MeasureAsync(filter, cutoff, [], token);
        Assert.Empty(empty.Buckets);
        Assert.Empty(empty.Activity.Marks);
        Assert.Null(empty.Oldest);
        Assert.Equal(Statistics.Measure([]), empty.Summary.Statistics);
        var initial = await archive.BrowseAsync(filter, cutoff, token);
        Assert.Empty(initial.Choices);
        Assert.Equal(0, initial.Scheduled);
        Assert.Equal(0, initial.Manual);
        var failure = Event(job, end.AddMinutes(-1), 250, "http");
        await archive.AppendAsync([failure], token);
        var page = await archive.BrowseAsync(filter, cutoff, token);
        Assert.Empty(page.Rows);
        Assert.Equal(new HistoryChoice(job.Id, new("Fixture"), new("Shop")), Assert.Single(page.Choices));
        Assert.Equal(failure.Time, page.Oldest);
        Assert.Equal(1, page.Manual);
        var renamed = failure with { Id = new(Guid.NewGuid()), Name = new("Renamed") };
        await archive.AppendAsync([renamed], token);
        var newest = renamed.Id.Value.CompareTo(failure.Id.Value) > 0 ? renamed : failure;
        var missing = filter with { Portal = new PortalName("Missing") };
        var other = await archive.BrowseAsync(missing, cutoff, token);
        Assert.Equal(newest.Name.Value, Assert.Single(other.Choices).Name.Value);
        Assert.Equal(0, other.Manual);
        Assert.Empty(other.Rows);
        var catalogue = await archive.ActivityAsync(filter, [job.Id], token);
        Assert.Empty(catalogue.Marks);
        var summary = await archive.TotalsAsync(filter, token);
        Assert.Equal(Statistics.Measure([]), summary.Statistics);
        Assert.Equal(0, summary.Manual);
    }

    [PostgresFact]
    public async Task ActiveIncidentOutlivesOpeningWithoutKeepingExpiredLinksOrCountersAsync()
    {
        await using var pool = await LocalDatabase.CreatePoolAsync();
        var token = CancellationToken.None;
        var storage = new Postgres(pool);
        _ = await storage.LoadAsync(token);
        var job = Definition();
        var actor = AuditActor.System;
        Assert.True(await storage.CommitAsync(null, job, actor, new("create"), token));
        var settings = new PortalStore(pool);
        var archive = new Archive(pool);
        var now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        await settings.AlertsAsync(new(true, new(1)), actor, token);
        var first = Event(job, now.AddDays(-4), 10, "http");
        var opening = Event(job, now.AddDays(-2), 10, "http");
        var last = Event(job, now.AddHours(-2), 10, "http");
        await archive.AppendAsync([first, Event(job, now.AddDays(-3), 10), opening, last], token);
        var reserved = await settings.ClaimAsync([], token);
        await settings.AcknowledgeAsync(reserved!.EventId, false, token);
        await using var digest = pool.DataSource.CreateCommand(
            "INSERT INTO keepwarm_digests VALUES ('weekly',now()-interval '3 days',false)");
        _ = await digest.ExecuteNonQueryAsync(token);
        var prior = await settings.AlertsAsync(token);
        Assert.Equal(2, prior.Pending);
        Assert.Equal(2, prior.Failed);
        var filter = new RunQuery(job.Id.Value, null, null, null, null, null, null).Filter(now);
        var current = await archive.TimelineAsync(filter, token);
        Assert.Empty(current.Items);
        var active = Assert.Single(current.Active);
        Assert.Equal(opening.Id, active.Opening);
        Assert.Equal("pending", active.Delivery!.Value);
        Assert.Equal(last.Id, active.Failure);
        Assert.Empty((await archive.TimelineAsync(filter with { Portal = new("Other") }, token)).Active);

        var floor = now.AddDays(-1);
        _ = await archive.ChangeAsync(new(1), new(7), floor, actor, token);
        var trimmed = await settings.AlertsAsync(token);
        Assert.Equal(0, trimmed.Pending);
        Assert.Equal(0, trimmed.Failed);
        Assert.Null(await settings.ClaimAsync([], token));
        Assert.Null(Assert.Single((await archive.TimelineAsync(filter, token)).Active).Opening);
        _ = await archive.PurgeAsync(floor, token);
        var remaining = Assert.Single((await new Archive(pool).TimelineAsync(filter, token)).Active);
        Assert.Null(remaining.Opened);
        Assert.Null(remaining.Delivery);
        Assert.Equal(last.Id, remaining.Failure);
        await archive.AppendAsync([Event(job, now.AddSeconds(-1), 10)], token);
        Assert.Empty((await archive.TimelineAsync(filter, token)).Active);
    }

    [PostgresFact]
    public async Task IncidentDeliveryIsReservedOnceAcrossAdaptersAsync()
    {
        await using var pool = await LocalDatabase.CreatePoolAsync();
        var token = CancellationToken.None;
        var storage = new Postgres(pool);
        var job = Definition();
        _ = await storage.LoadAsync(token);
        _ = await storage.CommitAsync(null, job, new("admin:alice"), new("create"), token);
        var settings = new PortalStore(pool);
        var archive = new Archive(pool);
        var now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        var window = new Maintenance(job.Spec.Portal, now.AddMinutes(-5), now.AddMinutes(1));
        await settings.WindowAsync(window.Portal, window, AuditActor.System, token);
        Assert.Equal(window, Assert.Single(await settings.WindowsAsync(token)));
        await settings.AlertsAsync(new(true, new(1)), AuditActor.System, token);
        await archive.AppendAsync([Event(job, now.AddSeconds(-3), 15, "http")], token);
        Assert.Null(await settings.ClaimAsync([], token));
        await settings.WindowAsync(window.Portal, null, AuditActor.System, token);
        var failure = Event(job, now.AddSeconds(-2), 25, "http");
        await archive.AppendAsync([failure], token);
        var notice = await settings.ClaimAsync([], token);
        Assert.Equal(failure.Id, notice!.EventId);
        Assert.Equal("opened", notice.Kind.Value);
        var after = new PortalStore(pool);
        Assert.Null(await after.ClaimAsync([], token));
        await after.AcknowledgeAsync(notice.EventId, false, token);
        Assert.Equal(1, (await after.AlertsAsync(token)).Failed);
        await archive.AppendAsync([failure, Event(job, now.AddSeconds(-1), 12)], token);
        var recovery = await after.ClaimAsync([], token);
        Assert.Equal("recovered", recovery!.Kind.Value);
        var filter = new RunQuery(job.Id.Value, null, null, null, null, null, null, "Shop").Filter(now);
        var pending = await archive.IncidentsAsync(filter, token);
        Assert.Equal(1, pending.AffectedJobs);
        Assert.Equal(2, pending.Failures);
        Assert.Equal(1, pending.AlertsOpened);
        Assert.Equal(1, pending.AlertsRecovered);
        Assert.Equal(2, pending.Unconfirmed);
        Assert.Equal(failure.Time, pending.LastFailure);
        await after.AcknowledgeAsync(recovery.EventId, true, token);
        Assert.Equal(1, (await archive.IncidentsAsync(filter, token)).Unconfirmed);
        var timeline = await archive.TimelineAsync(filter, token);
        Assert.Equal(2, timeline.Total);
        Assert.Equal(1, timeline.Opened);
        Assert.Equal(1, timeline.Recovered);
        Assert.All(timeline.Items, entry =>
        {
            Assert.Equal(failure.Id, entry.Opening);
            Assert.Equal(failure.Id, entry.Failure);
            Assert.Equal(recovery.EventId, entry.Recovery);
            Assert.Equal("recovered", entry.State.Value);
            Assert.Equal("combined", Assert.Single(entry.Channels).Channel.Value);
        });
        Assert.Empty((await archive.TimelineAsync(filter with { Portal = new("Other") }, token)).Items);
        var empty = await archive.IncidentsAsync(filter with { Portal = new PortalName("Other") }, token);
        Assert.Equal(0, empty.Failures);
        Assert.Null(empty.LastFailure);
        Assert.Null(await after.ClaimAsync([], token));
    }

    [PostgresFact]
    public async Task DelayedObservationsUseMaintenanceAtCompletionAsync()
    {
        await using var pool = await LocalDatabase.CreatePoolAsync();
        var token = CancellationToken.None;
        var storage = new Postgres(pool);
        _ = await storage.LoadAsync(token);
        var job = Definition();
        _ = await storage.CommitAsync(null, job, new("admin:tester"), new("create"), token);
        var settings = new PortalStore(pool);
        await settings.AlertsAsync(new(true, new(1)), AuditActor.System, token);
        var archive = new Archive(pool);
        var clock = new Clock { Now = DateTimeOffset.UtcNow.AddMinutes(-5) };
        var registry = new Registry(clock, Options.Create(new Limits()));
        registry.Publish(job.Id, job);
        var portal = job.Spec.Portal;
        var window = new Maintenance(portal, clock.Now, clock.Now.AddMinutes(1));

        async Task<Run> CompleteAsync(Result result)
        {
            _ = registry.Dispatch(job.Id);
            registry.Finish(await registry.TakeAsync(token), result);
            return await registry.DequeueAsync(token);
        }

        var error = new Result(503, "http", 12);
        var ok = new Result(200, null, 8);
        registry.SetWindow(portal, window);
        var muted = await CompleteAsync(error);
        Assert.True(muted.InMaintenance);
        clock.Now = window.Ends;
        var opened = await CompleteAsync(error);
        Assert.False(opened.InMaintenance);
        var next = new Maintenance(portal, clock.Now, clock.Now.AddMinutes(1));
        registry.SetWindow(portal, next);
        clock.Advance(10);
        var ignoredRecovery = await CompleteAsync(ok);
        Assert.True(ignoredRecovery.InMaintenance);
        registry.SetWindow(portal, null);
        clock.Advance(10);
        var recovered = await CompleteAsync(ok);

        // The current DB window no longer describes the earlier completions.
        await archive.AppendAsync([muted], token);
        Assert.Null(await settings.ClaimAsync([], token));
        await settings.WindowAsync(portal, next, AuditActor.System, token);
        await archive.AppendAsync([opened], token);
        await settings.WindowAsync(portal, null, AuditActor.System, token);
        Assert.Null(await settings.ClaimAsync([portal], token));
        Assert.Equal(opened.Id, (await settings.ClaimAsync([], token))!.EventId);
        await archive.AppendAsync([ignoredRecovery], token);
        Assert.Null(await settings.ClaimAsync([], token));
        await archive.AppendAsync([recovered], token);
        Assert.Equal(recovered.Id, (await settings.ClaimAsync([], token))!.EventId);
        Assert.Null(await settings.ClaimAsync([], token));
    }

    [PostgresFact]
    public async Task DigestClaimsAndResponseRulesSurviveRestartsAsync()
    {
        await using var pool = await LocalDatabase.CreatePoolAsync();
        var token = CancellationToken.None;
        var storage = new Postgres(pool);
        _ = await storage.LoadAsync(token);
        var draft = new Draft("Read", "Check worker", "https://example.test", "GET",
            600, 5, true, null, null, "Shop", 202, "ready", "status", "ready", 200, 1);
        var job = new Definition(new(Guid.NewGuid()), new(1), draft.Parse());
        Assert.True(await storage.CommitAsync(null, job, AuditActor.System, new("create"), token));
        Assert.Equal(job, Assert.Single(await storage.LoadAsync(token)));
        var store = new PortalStore(pool);
        var end = DateTimeOffset.UtcNow.AddDays(1);
        Assert.False(await store.ReserveAsync(DigestCadence.Daily, end, token));
        await store.AlertsAsync(new(false, new(3), true, true), AuditActor.System, token);
        Assert.True((await store.AlertsAsync(token)).Weekly);
        Assert.True(await store.ReserveAsync(DigestCadence.Daily, end, token));
        var restarted = new PortalStore(pool);
        Assert.False(await restarted.ReserveAsync(DigestCadence.Daily, end, token));
        Assert.True(await restarted.ReserveAsync(DigestCadence.Weekly, end, token));
        await restarted.RecordAsync(DigestCadence.Daily, end, true, token);
        await restarted.RecordAsync(DigestCadence.Weekly, end, false, token);
        Assert.Equal(1, (await restarted.AlertsAsync(token)).Failed);
        await restarted.AlertsAsync(new(false, new(3), false, false), AuditActor.System, token);
        Assert.False(await restarted.ReserveAsync(DigestCadence.Daily, end.AddDays(1), token));
    }

    [PostgresFact]
    public async Task ImportConflictRollsBackJobsAndAuditTogetherAsync()
    {
        await using var pool = await LocalDatabase.CreatePoolAsync();
        var token = CancellationToken.None;
        var storage = new Postgres(pool);
        _ = await storage.LoadAsync(token);
        var job = Definition();
        var paused = job with { Spec = job.Spec with { Enabled = false } };
        Assert.False(await storage.ImportAsync([paused, paused], new("admin:tester"), token));
        Assert.Empty(await storage.LoadAsync(token));
        Assert.Empty(await storage.ChangesAsync(null, token));
        Assert.True(await storage.ImportAsync([paused], new("admin:tester"), token));
        var settings = new PortalStore(pool);
        var archive = new Archive(pool);
        await settings.AlertsAsync(new(false, new(4), true, true), new("admin:tester"), token);
        await settings.WindowAsync(default, null, new("admin:tester"), token);
        _ = await archive.ChangeAsync(new(8), new(7), DateTimeOffset.UnixEpoch, new("admin:tester"), token);
        var changes = await storage.ChangesAsync(null, token);
        Assert.Equal(["retention", "maintenance", "notifications", "import"], changes.Select(c => c.Action.Value));
        Assert.All(changes, c => Assert.Equal("admin:tester", c.Actor.Value));
        Assert.Null(changes[0].JobId);
        Assert.Equal(job.Id, changes[^1].JobId);
    }

    [PostgresFact]
    public async Task ReplacedTargetCannotInheritAnIncidentAcrossRestartsAsync()
    {
        await using var pool = await LocalDatabase.CreatePoolAsync();
        var token = CancellationToken.None;
        var storage = new Postgres(pool);
        _ = await storage.LoadAsync(token);
        var settings = new PortalStore(pool);
        await settings.AlertsAsync(new(true, new(3)), AuditActor.System, token);
        var archive = new Archive(pool);
        var job = Definition();
        var now = DateTimeOffset.UtcNow;
        Assert.True(await storage.CommitAsync(null, job, AuditActor.System, new("create"), token));
        await archive.AppendAsync([Event(job, now.AddMinutes(-8), 5, "http"),
            Event(job, now.AddMinutes(-7), 5, "http")], token);
        var moved = job with { Revision = new(2), Spec = job.Spec with { Portal = new("Billing") } };
        Assert.True(await storage.CommitAsync(job, moved, AuditActor.System, new("edit"), token));
        var loaded = Assert.Single(await storage.LoadAsync(token));
        Assert.Equal(2, loaded.HealthSince.Value);
        var cutoff = now.AddDays(-1);
        Assert.Empty(await archive.RestoreAsync(cutoff, token));
        await archive.AppendAsync([Event(job, now.AddMinutes(-6), 5, "http"),
            Event(moved, now.AddMinutes(-5), 10, "http")], token);
        Assert.Null(await settings.ClaimAsync([], token));
        var renamed = moved with { Revision = new(3), Spec = moved.Spec with { Name = new("Renamed") } };
        Assert.True(await storage.CommitAsync(loaded, renamed, AuditActor.System, new("edit"), token));
        Assert.Equal(2, Assert.Single(await storage.LoadAsync(token)).HealthSince.Value);
        _ = Assert.Single(Assert.Single(await archive.RestoreAsync(cutoff, token)).FailureTicks);
        var third = Event(renamed, now.AddMinutes(-3), 10, "http");
        await archive.AppendAsync([Event(renamed, now.AddMinutes(-4), 10, "http"), third], token);
        Assert.Equal(third.Id, (await settings.ClaimAsync([], token))!.EventId);
        await archive.AppendAsync([Event(job, now.AddMinutes(-2), 5)], token);
        Assert.Null(await settings.ClaimAsync([], token));
        Assert.Equal(3, Assert.Single(await archive.RestoreAsync(cutoff, token)).FailureTicks.Length);
        var all = new RunQuery(null, null, null, null, null, null, null).Filter(now);
        Assert.Equal(7, (await archive.PageAsync(all, token)).Length);
    }

    [PostgresFact]
    public async Task ScheduleEvidenceIsIndependentOfManualMarksAndReportRangeAsync()
    {
        await using var pool = await LocalDatabase.CreatePoolAsync();
        var token = CancellationToken.None;
        var storage = new Postgres(pool);
        _ = await storage.LoadAsync(token);
        var job = Definition();
        Assert.True(await storage.CommitAsync(null, job, AuditActor.System, new("create"), token));
        var archive = new Archive(pool);
        var end = DateTimeOffset.FromUnixTimeSeconds(1800000000);
        var filter = new RunQuery(null, null, null, null, null, null, null).Filter(end);
        var cutoff = end.AddDays(-7);
        var ok = Event(job, end.AddHours(-3), 50) with { Due = end.AddHours(-3).AddSeconds(-1) };
        Run Skip(int minutes, string reason)
        {
            return Run.Create(job, new(Guid.NewGuid()), end.AddMinutes(-minutes), null, reason);
        }

        var newest = Skip(5, "capacity");
        await archive.AppendAsync([ok, Skip(55, "maintenance"), Skip(45, "busy"),
            Skip(35, "delayed"), Skip(15, "capacity"), newest], token);
        await archive.AppendAsync([.. Enumerable.Range(1, 25).Select(n => Event(job, end.AddSeconds(-n), 10))], token);
        var report = await archive.MeasureAsync(filter, cutoff, [job.Id], token);
        Assert.Equal(new ScheduleTotals(0, 0, 4), report.Summary.Schedule);
        Assert.Equal(100, report.Summary.Statistics.Rate);
        Assert.All(report.Activity.Marks, m => Assert.Null(m.Due));
        var evidence = report.Activity.Schedules[job.Id];
        Assert.Equal(newest.Id, evidence.Id);
        Assert.Equal(4, evidence.Missed);
        Assert.Equal(ok.Start, evidence.Attempt);
        Assert.Equal(ok.Finish, evidence.Success);
        var narrow = new RunQuery(null, end.AddSeconds(-1), end, "failure", null, null, null).Filter(end);
        var activity = await archive.ActivityAsync(narrow, [job.Id], token, cutoff);
        Assert.Empty(activity.Marks);
        Assert.Equal(evidence, activity.Schedules[job.Id]);
        var expired = await archive.ActivityAsync(narrow, [job.Id], token, end.AddMinutes(-10));
        Assert.Null(expired.Schedules[job.Id].Success);
        Assert.Equal(1, expired.Schedules[job.Id].Missed);
        var cancelled = Event(job, end.AddSeconds(-1), 20, "cancelled") with { Due = end.AddSeconds(-2) };
        await archive.AppendAsync([cancelled], token);
        var totals = await archive.TotalsAsync(filter, token);
        Assert.Equal(new ScheduleTotals(1, 0, 4), totals.Schedule);
        Assert.Equal(20, totals.Schedule.ExecutionRate);
        Assert.Equal(0, (await archive.ActivityAsync(filter, [job.Id], token)).Schedules[job.Id].Missed);
    }

    [PostgresFact]
    public async Task PublicationAndScheduledUptimeSurviveRestartAsync()
    {
        await using var pool = await LocalDatabase.CreatePoolAsync();
        var storage = new Postgres(pool);
        var settings = new PortalStore(pool);
        var token = CancellationToken.None;
        Assert.Empty(await storage.LoadAsync(token));
        Assert.False((await settings.PublicationAsync(token)).Enabled);
        var job = Definition();
        var actor = new AuditActor("admin:alice");
        Assert.True(await storage.CommitAsync(null, job, actor, new("create"), token));
        var published = new DashboardPublication(true, new(2), [PublicListing.Suggest(job)]);
        await settings.PublishAsync(published, actor, token);
        _ = await Assert.ThrowsAsync<RejectedException>(() => settings.PublishAsync(published, actor, token));
        _ = await storage.LoadAsync(token);
        var loaded = await new PortalStore(pool).PublicationAsync(token);
        Assert.True(loaded.Enabled);
        Assert.Equal(PublicListing.Suggest(job), Assert.Single(loaded.Jobs));

        var archive = new Archive(pool);
        var end = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        Run Scheduled(DateTimeOffset time, string? error = null)
        {
            return Event(job, time, 30, error) with { Due = time.AddSeconds(-1) };
        }

        var latest = Scheduled(end.AddMinutes(-1), "http");
        await archive.AppendAsync([
            Scheduled(end.AddDays(-1).AddSeconds(-1)), Scheduled(end.AddDays(-1)),
            Scheduled(end.AddHours(-2)), Scheduled(end.AddMinutes(-20)),
            Event(job, end.AddMinutes(-15), 100), latest
        ], token);
        var report = await archive.UptimeAsync(end, end.AddDays(-7), [job.Id], token);
        Assert.Equal(latest.Id, report.Schedules[job.Id].Id);
        Assert.Equal([new UptimeBucket(job.Id, 0, new(1, 1)), new(job.Id, 22, new(1, 1)),
            new(job.Id, 23, new(1, 2))], report.Buckets.OrderBy(b => b.Hour));
        var restricted = await archive.UptimeAsync(end, end.AddMinutes(-5), [job.Id], token);
        Assert.Equal(new UptimeBucket(job.Id, 23, new(0, 1)), Assert.Single(restricted.Buckets));

        await settings.PublishAsync(new(false, new(3), []), actor, token);
        Assert.False((await settings.PublicationAsync(token)).Enabled);
        var changes = await storage.ChangesAsync(null, token);
        Assert.Equal(["publication", "publication", "create"], changes.Select(c => c.Action.Value));
        Assert.All(changes, c => Assert.Equal(actor, c.Actor));
    }

    [PostgresFact]
    public async Task RecurringCalendarRejectsStaleWritesAndRestoresSkipAndAnnouncementsAsync()
    {
        await using var pool = await LocalDatabase.CreatePoolAsync();
        var token = CancellationToken.None;
        var storage = new Postgres(pool);
        _ = await storage.LoadAsync(token);
        var settings = new PortalStore(pool);
        var actor = new AuditActor("admin:tester");
        var first = new SeriesChange("Shop", "weekly", "22:30", "Europe/Berlin", 120, true,
            ["Thursday", "Friday"], Announce: true).Parse();
        await settings.SaveSeriesAsync(first, actor, token);
        var time = DateTimeOffset.UnixEpoch;
        var start = first.Upcoming(time)[0].Starts;
        await settings.SaveSeriesAsync(first.SkipNext(time, start), actor, token);
        _ = await Assert.ThrowsAsync<RejectedException>(() => settings.SaveSeriesAsync(first, actor, token));
        await settings.WindowAsync(first.Portal, new(first.Portal, time, time.AddHours(1), true), actor, token);
        var restarted = new PortalStore(pool);
        var saved = Assert.Single(await restarted.SeriesAsync(token));
        Assert.Equal(2, saved.Revision.Value);
        Assert.True(saved.Announce);
        Assert.True(saved.Enabled);
        Assert.Equal(first.Zone.Id, saved.Zone.Id);
        Assert.Equal(first.Start, saved.Start);
        Assert.Equal(first.Duration, saved.Duration);
        Assert.Equal<DayOfWeek>(first.Days, saved.Days);
        Assert.Equal(start, saved.Skipped);
        Assert.False(saved.Includes(start));
        Assert.True(Assert.Single(await restarted.WindowsAsync(token)).Announce);
        var changes = await storage.ChangesAsync(null, token);
        Assert.Equal(["maintenance", "maintenance", "maintenance"], changes.Select(c => c.Action.Value));
        Assert.All(changes, c => Assert.Equal(actor, c.Actor));
    }

    private static Definition Definition() =>
        new(new(Guid.NewGuid()), new(1), new(new("Fixture"), new("Test schedule"),
            new("https://example.test/health?omitted=1"), new(60), new(10), true,
            new("POST", "{}", "application/json"), new("Shop")));

    private static Run Event(Definition job, DateTimeOffset end, long ms, string? error = null) =>
        Run.Create(job, new(Guid.NewGuid()), null, end.AddMilliseconds(-ms))
            .Complete(end, new(error == null ? 200 : 503, error, ms));
}
