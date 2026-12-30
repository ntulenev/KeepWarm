using KeepWarm.Models;
using KeepWarm.Persistence;

using Xunit;

namespace KeepWarm.Tests;

public sealed class StreakTests
{
    [Fact]
    public void IncompatibleHistoryCannotOverwriteAnActiveOrUnrelatedJob()
    {
        var spec = new JobSpec(new("Probe"), new("Test"), new("https://example.test/"),
            new(600), new(5), true, new("GET", null, null));
        var definition = new Definition(new(Guid.NewGuid()), new(1), spec);
        var now = DateTimeOffset.UtcNow;
        var job = new Job(definition, now);
        var run = Run.Create(definition, new(Guid.NewGuid()), null, now)
            .Complete(now, new(200, null, 5));
        var health = new Health(definition.Id, run, now, null, []);
        var other = new JobId(Guid.NewGuid());
        _ = Assert.Throws<ArgumentException>(() => job.Restore(new(other, run, now, null, [])));
        var otherRun = Run.Create(new(other, definition.Revision, spec), run.Id, null, now)
            .Complete(now, run.Result!);
        _ = Assert.Throws<ArgumentException>(() => job.Restore(new(definition.Id, otherRun, now, null, [])));
        _ = Assert.Throws<ArgumentException>(() => job.Restore(new(definition.Id, null!, now, null, [])));
        _ = Assert.Throws<ArgumentException>(() => job.Restore(new(definition.Id, run, now, null, default)));
        Assert.Null(job.State.Latest);
        var active = job.Claim(now, true, true, now.AddDays(-7), _ => throw new InvalidOperationException());
        Assert.NotNull(active);
        _ = Assert.Throws<ArgumentException>(() => job.Restore(health));
        Assert.Equal(active.Id, job.State.Active!.Id);
    }

    [PostgresFact]
    public async Task ReloadedStreakRollsForwardOneFailureAtATimeAsync()
    {
        await using var pool = await LocalDatabase.CreatePoolAsync();
        var storage = new Postgres(pool);
        var archive = new Archive(pool);
        var token = CancellationToken.None;
        _ = await storage.LoadAsync(token);
        var spec = new JobSpec(new("Probe"), new("Test"), new("https://example.test/"),
            new(600), new(5), false, new("GET", null, null));
        var definition = new Definition(new(Guid.NewGuid()), new(1), spec);
        _ = await storage.CommitAsync(null, definition, AuditActor.System, new("create"), token);
        var now = DateTimeOffset.FromUnixTimeSeconds(1800000000);
        Run Sample(int days, bool ok = false)
        {
            var time = now.AddDays(-days);
            return Run.Create(definition, new(Guid.NewGuid()), null, time)
                .Complete(time, ok ? new(200, null, 1) : new(503, "http", 1));
        }

        await archive.AppendAsync([Sample(6), Sample(5, true), Sample(4), Sample(3),
            Sample(0)], token);
        var job = new Job(definition, now);
        job.Restore(Assert.Single(await archive.RestoreAsync(now.AddDays(-7), token)));
        Assert.Equal(3, job.State.Streak);
        job.Expire(now.AddDays(-3));
        Assert.Equal(2, job.State.Streak);
        job.Expire(now.AddDays(-1));
        Assert.Equal(1, job.State.Streak);
        job.Restore(Assert.Single(await archive.RestoreAsync(now.AddDays(-1), token)));
        Assert.Equal(1, job.State.Streak);

        // A prior success and two failures have the same persisted microsecond.
        var instant = now.AddSeconds(1);
        Run Tied(int key, bool success)
        {
            var id = new RunId(new Guid(key, 0, 0, new byte[8]));
            return Run.Create(definition, id, null, instant)
                .Complete(instant, success ? new(200, null, 1) : new(503, "http", 1));
        }
        await archive.AppendAsync([Tied(1, false), Tied(2, true), Tied(3, false)], token);
        job.Restore(Assert.Single(await archive.RestoreAsync(instant, token)));
        Assert.Equal(1, job.State.Streak);
        await archive.AppendAsync([Tied(4, true)], token);
        job.Restore(Assert.Single(await archive.RestoreAsync(instant, token)));
        Assert.Equal(0, job.State.Streak);
    }
}
