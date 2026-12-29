using KeepWarm.Models;
using KeepWarm.Persistence;

using Xunit;

namespace KeepWarm.Tests;

public sealed class StreakTests
{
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
        _ = await storage.CommitAsync(null, definition, "test", "create", token);
        var now = DateTimeOffset.FromUnixTimeSeconds(1800000000);
        Run Sample(int days, bool ok = false)
        {
            var time = now.AddDays(-days);
            return Run.Create(definition, new(Guid.NewGuid()), null, time) with
            {
                Finish = time,
                Result = ok ? new(200, null, 1) : new(503, "http", 1)
            };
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
    }
}
