using KeepWarm.InMemory;
using KeepWarm.Logic;
using KeepWarm.Models;
using KeepWarm.Persistence;

using Microsoft.Extensions.Options;

using Xunit;

namespace KeepWarm.Tests;

public sealed class DeadlineTests
{
    [PostgresFact]
    public async Task RepeatedStartsSkipElapsedSlotsAndKeepTheSavedPhaseAsync()
    {
        await using var pool = await LocalDatabase.CreatePoolAsync();
        var storage = new Postgres(pool);
        var token = CancellationToken.None;
        _ = await storage.LoadAsync(token);
        var archive = new Archive(pool);
        var clock = new Clock { Now = _start };
        var job = Definition.Schedule(null, _spec, _start, [], 0);
        Assert.True(await storage.CommitAsync(null, job, AuditActor.System, new("create"), token));

        async Task<Registry> RestartAsync(int minute, int due)
        {
            clock.Now = _start.AddMinutes(minute);
            var current = Assert.Single(await storage.LoadAsync(token));
            var registry = new Registry(clock, Options.Create(new Limits()));
            registry.Publish(job.Id, current);
            Assert.Equal(_start.AddMinutes(due), Assert.Single(registry.Read().Jobs).Next);
            _ = registry.Dispatch();
            Assert.Empty(registry.Read().Runs);
            return registry;
        }

        _ = await RestartAsync(4, 10);
        var first = await RestartAsync(9, 10);
        Assert.NotNull(first.Dispatch(job.Id));
        first.Finish(await first.TakeAsync(token), new(200, null, 10));
        await archive.AppendAsync(first.Read().Runs, token);
        Assert.Null(Assert.Single(await storage.LoadAsync(token)).SavedDue);

        var second = await RestartAsync(10, 10);
        second.Finish(await second.TakeAsync(token), new(200, null, 10));
        await archive.AppendAsync(second.Read().Runs, token);
        Assert.Equal(_start.AddMinutes(20), Assert.Single(await storage.LoadAsync(token)).SavedDue);

        var resumed = await RestartAsync(47, 50);
        clock.Advance(180);
        _ = resumed.Dispatch();
        resumed.Finish(await resumed.TakeAsync(token), new(200, null, 10));
        await archive.AppendAsync(resumed.Read().Runs, token);
        await archive.AppendAsync(second.Read().Runs, token);
        Assert.Equal(_start.AddHours(1), Assert.Single(await storage.LoadAsync(token)).SavedDue);

        var view = Assert.Single(resumed.Read().Jobs);
        var changed = Definition.Schedule(view, _spec with { Interval = new(900) }, clock.Now, [view], 0);
        Assert.True(await storage.CommitAsync(view.Job, changed, AuditActor.System, new("edit"), token));
        Assert.Null(Assert.Single(await storage.LoadAsync(token)).SavedDue);
        _ = await RestartAsync(51, 65);
    }

    [PostgresFact]
    public async Task GapEvidenceIsClippedAroundMaintenanceAndSurvivesReloadAsync()
    {
        await using var pool = await LocalDatabase.CreatePoolAsync();
        var token = CancellationToken.None;
        _ = await new Postgres(pool).LoadAsync(token);
        var registry = new Registry(new Clock { Now = _start }, Options.Create(new Limits()));
        var job = Definition.Schedule(null, _spec, _start, [], 0);
        registry.Publish(job.Id, job);
        var paused = Definition.Schedule(null, _spec with { Enabled = false }, _start, [], 0);
        registry.Publish(paused.Id, paused);
        registry.SetWindow(_spec.Portal, new(_spec.Portal, _start.AddMinutes(20), _start.AddMinutes(40)));
        var store = new MonitoringStore(pool);
        var monitoring = new Monitoring(store);
        var cutoff = _start.AddHours(-1);
        _ = await monitoring.ObserveAsync(_start, cutoff, false, registry.Read(), token);
        _ = await monitoring.ObserveAsync(_start.AddSeconds(1), cutoff, true, registry.Read(), token);
        var end = _start.AddHours(1);
        _ = await new Monitoring(store).ObserveAsync(end, cutoff, false, registry.Read(), token);
        var restored = await store.LoadAsync(cutoff, token);
        var gap = Assert.Single(restored!.Gaps);
        Assert.Equal(GapCause.Restart, gap.Cause);
        Assert.Equal([1, 2], gap.Schedules!.Value.Select(s => s.Count));
        var clipped = restored.Measure(_start.AddMinutes(11), end.AddMinutes(-10));
        var only = Assert.Single(Assert.Single(clipped!.Gaps).Schedules!.Value);
        Assert.Equal(job.Id, only.Job);
        Assert.Equal(_start.AddMinutes(40), only.First);
        Assert.Equal(1, only.Count);
        Assert.Empty(Assert.Single(restored.Measure(_start.AddMinutes(42),
            _start.AddMinutes(49))!.Gaps).Schedules!.Value);
    }

    private static readonly DateTimeOffset _start =
        DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
    private static readonly JobSpec _spec = new(new("Probe"), new("Test"), new("https://example.test/"),
        new(600), new(10), true, new("GET", null, null), new("Shop"));
}
