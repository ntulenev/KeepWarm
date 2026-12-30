using KeepWarm.InMemory;
using KeepWarm.Logic;
using KeepWarm.Models;
using KeepWarm.Persistence;
using KeepWarm.Transport;

using Microsoft.Extensions.Options;

using Xunit;

namespace KeepWarm.Tests;

public sealed class PublicationTests
{
    [Fact]
    public void PublicLabelsAndKeysAreValidatedAsOnePolicy()
    {
        var job = Job("Billing");
        var entry = PublicListing.Suggest(job);
        _ = Assert.Throws<InvalidFieldException>(() => new PublicListing(default, new("Site"), default));
        _ = Assert.Throws<InvalidFieldException>(() => new PublicListing(job.Id, new("www.site.test"), default));
        _ = Assert.Throws<InvalidFieldException>(() => new PublicListing(job.Id, new("Job"), new("https://a.test")));
        _ = Assert.Throws<InvalidFieldException>(() => new DashboardPublication(true, new(1), [entry, entry]));
        var other = Job("billing");
        _ = Assert.Throws<InvalidFieldException>(() => new DashboardPublication(true, new(1),
            [entry, PublicListing.Suggest(other)]));
        _ = new DashboardPublication(true, new(1), [entry, new(other.Id, entry.Name, new("Other"))]);
        _ = Assert.Throws<InvalidFieldException>(() => new ListingInput(job.Id.Value, "Site", " ").Parse());
        _ = Assert.Throws<InvalidFieldException>(() => new PublicationVersion(0));
    }

    [Fact]
    public async Task PreviewAndCachedReportsUseOnlyApprovedIdentitiesAsync()
    {
        var token = CancellationToken.None;
        var actor = AuditActor.System;
        var clock = new Clock { Now = DateTimeOffset.UnixEpoch.AddDays(10) };
        var registry = new Registry(clock, Options.Create(new Limits()));
        var gap = clock.Now.AddHours(-2);
        var archive = new TestArchive(registry)
        {
            Loss = new(1, false, [new(gap, gap)]),
            Current = new(clock.Now.AddDays(-1), clock.Now, false,
                [new(gap.AddHours(-2), gap.AddHours(-1), GapCause.Heartbeat)])
        };
        using var settings = new PortalSettings(registry, archive, Options.Create(new AlertDelivery()));
        using var history = new History(registry, archive, clock, archive);
        await history.InitializeAsync(token);
        using var dashboard = new PublicDashboard(settings, registry, history, archive, clock);
        var jobs = Enumerable.Range(1, 20).Select(i => Job("Internal " + i)).ToArray();
        foreach (var job in jobs)
        {
            registry.Publish(job.Id, job);
        }

        var first = new PublicListing(jobs[0].Id, new("Checkout"), new("Services"));
        var second = new PublicListing(jobs[1].Id, new("Support"), new("Services"));
        var draft = new DashboardPublication(true, settings.Publication.Version, [first, second]);
        var preview = await dashboard.PreviewAsync(draft, token);
        Assert.Equal(["Checkout", "Support"], preview.Jobs.Select(j => j.Name.Value));
        Assert.Equal(24, preview.IncompleteHours.Length);
        Assert.True(preview.IncompleteHours[22]);
        Assert.True(preview.IncompleteHours[20]);
        Assert.False(preview.IncompleteHours[21]);
        Assert.Equal(2, preview.IncompleteHours.Count(value => value));
        Assert.Collection(archive.Requested,
            id => Assert.Equal(first.Job, id),
            id => Assert.Equal(second.Job, id));
        Assert.Null(await dashboard.ReadAsync(token));
        await settings.PublishAsync(draft, actor, token);
        _ = await Assert.ThrowsAsync<RejectedException>(() => settings.PublishAsync(draft, actor, token));
        var live = await dashboard.ReadAsync(token);
        Assert.Same(live, await dashboard.ReadAsync(token));
        Assert.Equal(preview.Jobs.Select(j => j.Name), live!.Jobs.Select(j => j.Name));
        var renamed = jobs[0] with { Revision = new(2), Spec = jobs[0].Spec with { Name = new("Changed") } };
        registry.Publish(first.Job, renamed);
        var added = Job("Checkout");
        registry.Publish(added.Id, added);
        clock.Advance(16);
        Assert.Equal("Checkout", (await dashboard.ReadAsync(token))!.Jobs[0].Name.Value);
        registry.Publish(second.Job, null);
        _ = Assert.Single((await dashboard.ReadAsync(token))!.Jobs);
        var replacing = new DashboardPublication(true, settings.Publication.Version, [second]);
        var missingPreview = await Assert.ThrowsAsync<RejectedException>(() =>
            dashboard.PreviewAsync(replacing, token));
        var missingSave = await Assert.ThrowsAsync<RejectedException>(() =>
            settings.PublishAsync(replacing, actor, token));
        Assert.Equal(RejectionCode.Missing, missingPreview.Code);
        Assert.Equal(missingPreview.Code, missingSave.Code);
        clock.Advance(16);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        archive.ReadAllowed = gate.Task;
        var reading = dashboard.ReadAsync(token);
        Assert.False(reading.IsCompleted);
        var changed = new PublicListing(first.Job, new("New label"), first.Portal);
        await settings.PublishAsync(new(true, settings.Publication.Version, [changed]), actor, token);
        gate.SetResult();
        Assert.Equal("New label", Assert.Single((await reading)!.Jobs).Name.Value);

        clock.Advance(16);
        gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        archive.ReadAllowed = gate.Task;
        reading = dashboard.ReadAsync(token);
        await settings.PublishAsync(new(false, settings.Publication.Version, [changed]), actor, token);
        gate.SetResult();
        Assert.Null(await reading);
        await settings.PublishAsync(new(true, settings.Publication.Version, [changed]), actor, token);
        registry.Publish(first.Job, null);
        Assert.Null(await dashboard.ReadAsync(token));
        _ = Assert.Throws<InvalidFieldException>(() => new DashboardPublication(true, new(1), []));
    }

    [Fact]
    public async Task RevokingAnAnnouncementInvalidatesBothCachedAndPendingReportsAsync()
    {
        var clock = new Clock { Now = DateTimeOffset.UnixEpoch.AddDays(10) };
        var registry = new Registry(clock, Options.Create(new Limits()));
        var archive = new TestArchive(registry);
        using var settings = new PortalSettings(registry, archive, Options.Create(new AlertDelivery()));
        using var history = new History(registry, archive, clock, archive);
        var token = CancellationToken.None;
        await history.InitializeAsync(token);
        using var dashboard = new PublicDashboard(settings, registry, history, archive, clock);
        var job = Job("Billing");
        registry.Publish(job.Id, job);
        var portal = job.Spec.Portal;
        var actor = AuditActor.System;
        await settings.PublishAsync(new(true, settings.Publication.Version, [PublicListing.Suggest(job)]), actor, token);
        var window = new Maintenance(portal, clock.Now, clock.Now.AddHours(1), true);
        registry.SetWindow(portal, window);
        var announced = (await dashboard.ReadAsync(token))!.Jobs[0].Maintenance;
        Assert.Equal(new MaintenanceNotice(window.Starts, window.Ends), announced);
        registry.SetWindow(portal, new(portal, window.Starts, window.Ends));
        Assert.Null((await dashboard.ReadAsync(token))!.Jobs[0].Maintenance);
        registry.SetWindow(portal, window);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        archive.ReadAllowed = gate.Task;
        var pending = dashboard.ReadAsync(token);
        Assert.False(pending.IsCompleted);
        registry.SetWindow(portal, null);
        gate.SetResult();
        Assert.Null((await pending)!.Jobs[0].Maintenance);
    }

    [PostgresFact]
    public async Task UpgradeCapturesExistingVisibilityOnlyOnceAsync()
    {
        await CheckUpgradeAsync(true);
        await CheckUpgradeAsync(false);
    }

    private static async Task CheckUpgradeAsync(bool enabled)
    {
        var token = CancellationToken.None;
        await using var pool = await LocalDatabase.CreatePoolAsync();
        var storage = new Postgres(pool);
        _ = await storage.LoadAsync(token);
        var original = Job("Shop");
        var actor = AuditActor.System;
        Assert.True(await storage.CommitAsync(null, original, actor, new("create"), token));
        await using var prior = pool.DataSource.CreateCommand("""
            DROP TABLE keepwarm_dashboard_jobs;
            ALTER TABLE keepwarm_settings DROP COLUMN publication_version;
            UPDATE keepwarm_settings SET dashboard_published=@enabled
            """);
        _ = prior.Parameters.AddWithValue("enabled", enabled);
        _ = await prior.ExecuteNonQueryAsync(token);
        _ = await storage.LoadAsync(token);
        var settings = new PortalStore(pool);
        var policy = await settings.PublicationAsync(token);
        Assert.Equal(enabled, policy.Enabled);
        Assert.Equal(enabled ? 1 : 0, policy.Jobs.Length);
        var imported = Job("New private job");
        Assert.True(await storage.ImportAsync([imported], actor, token));
        _ = await storage.LoadAsync(token);
        Assert.Equal(policy.Jobs.ToArray(), (await settings.PublicationAsync(token)).Jobs.ToArray());
        var listing = new PublicListing(original.Id, new("Orders"), new("Public"));
        await settings.PublishAsync(new(true, new(2), [listing]), actor, token);
        var renamed = original with { Revision = new(2), Spec = original.Spec with { Name = new("Renamed") } };
        Assert.True(await storage.CommitAsync(original, renamed, actor, new("edit"), token));
        _ = await storage.LoadAsync(token);
        Assert.Equal(listing, Assert.Single((await settings.PublicationAsync(token)).Jobs));
        Assert.True(await storage.CommitAsync(renamed, null, actor, new("remove"), token));
        var replacement = Job("Shop");
        Assert.True(await storage.CommitAsync(null, replacement, actor, new("create"), token));
        _ = await storage.LoadAsync(token);
        var empty = await settings.PublicationAsync(token);
        Assert.Empty(empty.Jobs);
        Assert.False(empty.Enabled);
        var audit = Assert.Single(await storage.ChangesAsync(null, token), e => e.Action.Value == "publication");
        Assert.Equal(actor, audit.Actor);
        Assert.Contains("jobs=1", audit.Detail);
        Assert.DoesNotContain("Orders", audit.Detail);
    }

    private static Definition Job(string name) =>
        new(new(Guid.NewGuid()), new(1), new(new(name), new("Test"), new("https://example.test/"),
            new(600), new(10), false, new("GET", null, null), new("Internal")));
}
