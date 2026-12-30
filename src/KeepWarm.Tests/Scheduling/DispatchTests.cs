using KeepWarm.InMemory;
using KeepWarm.Logic;
using KeepWarm.Models;

using Microsoft.Extensions.Options;

using Xunit;

namespace KeepWarm.Tests;

public sealed class DispatchTests
{
    [Fact]
    public async Task PreviewCannotReserveCapacityOrBypassRevisionAndStateChecksAsync()
    {
        var clock = new Clock();
        var options = Options.Create(new Limits { Jobs = 1 });
        var registry = new Registry(clock, options);
        using var schedules = new Schedules(registry, new TestStorage(), new FixturePolicy(), options);
        var spec = new JobSpec(new("First"), new("Test"), new("http://127.0.0.1/"),
            new(600), new(5), false, new("GET", null, null));
        var job = new Definition(new(Guid.NewGuid()), new(1), spec);
        registry.Publish(job.Id, job);
        var draft = spec with { Name = new("Second") };
        var preview = schedules.Preview([job.Id], null);
        Assert.Equal(clock.Now.AddSeconds(600), Assert.Single(preview.Starts));
        Assert.False(Assert.Single(schedules.Read().Jobs).Job.Spec.Enabled);
        Change Existing(string action, int revision = 1, JobId? target = null)
        {
            return new(new(action), target ?? job.Id, new(revision), null,
                new("agent:operator"), new(new string('F', 64)), null, null, null, AuditActor.System);
        }

        var resume = Existing("resume");
        async Task RejectAsync(Change change, string code)
        {
            var error = await Assert.ThrowsAsync<RejectedException>(() =>
                schedules.ExecuteAsync(change, CancellationToken.None));
            Assert.Equal(code, error.Code.Value);
        }

        await RejectAsync(Existing("pause"), "conflict");
        await RejectAsync(Existing("resume", target: new(Guid.NewGuid())), "missing");
        await RejectAsync(new(new("create"), null, null, draft, resume.Actor, resume.Fingerprint,
            null, null, null, AuditActor.System), "limit");
        _ = await Assert.ThrowsAsync<RejectedException>(() =>
            schedules.ImportAsync([draft], AuditActor.System, CancellationToken.None));
        _ = await Assert.ThrowsAsync<RejectedException>(() =>
            schedules.ImportAsync([], AuditActor.System, CancellationToken.None));
        _ = await schedules.ExecuteAsync(resume, CancellationToken.None);
        await RejectAsync(resume, "stale");
        var enabled = Existing("resume", 2);
        await RejectAsync(enabled, "conflict");
        await RejectAsync(Existing("remove", 2), "pause_and_wait");
        Assert.NotNull(registry.Dispatch(job.Id));
        _ = await schedules.ExecuteAsync(Existing("pause", 2), CancellationToken.None);
        await RejectAsync(Existing("remove", 3), "pause_and_wait");
    }

    [Theory]
    [InlineData("pause")]
    [InlineData("conflict")]
    [InlineData("cancel")]
    [InlineData("import")]
    [InlineData("create")]
    public async Task SlowWritesDoNotBlockUnrelatedTicksAsync(string action)
    {
        var clock = new Clock();
        var options = Options.Create(new Limits());
        var registry = new Registry(clock, options);
        var archive = new TestArchive(registry);
        using var history = new History(registry, archive, clock, archive);
        using var portals = new PortalSettings(registry, archive,
            Options.Create(new AlertDelivery()));
        var completion = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var storage = new TestStorage { Write = completion.Task };
        var scheduler = new Scheduler(registry, storage, options, history, portals);
        using var schedules = new Schedules(registry, storage,
            new FixturePolicy(), options);
        var spec = new JobSpec(new("First"), new("Test"), new("http://127.0.0.1/"),
            new(10), new(5), true, new("GET", null, null));
        var first = new Definition(new(Guid.NewGuid()), new(1), spec);
        var second = new Definition(new(Guid.NewGuid()), new(1),
            spec with { Name = new("Other") });
        registry.Publish(first.Id, first);
        registry.Publish(second.Id, second);
        using var stop = new CancellationTokenSource();
        var extra = spec with { Name = new("New"), Enabled = false };
        var adding = action is "import" or "create";
        Change command = new(new(adding ? "create" : "pause"),
            adding ? null : first.Id, adding ? null : first.Revision,
            adding ? extra : null, new("agent:operator"), new(new string('F', 64)),
            null, null, null, AuditActor.System);
        var write = action == "import"
            ? schedules.ImportAsync([extra], AuditActor.System, stop.Token)
            : schedules.ExecuteAsync(command, stop.Token);
        Assert.False(write.IsCompleted);
        clock.Advance(10);
        await scheduler.TickAsync(default).WaitAsync(TimeSpan.FromSeconds(2));
        var during = schedules.Read();
        Assert.Equal(clock.Now, during.Heartbeat);
        Assert.Equal(2, during.Jobs.Length);
        Assert.Equal(adding, during.Jobs.Single(j => j.Job.Id == first.Id).Active != null);
        var claim = during.Jobs.Single(j => j.Job.Id == second.Id).Active;
        Assert.NotNull(claim);

        if (action == "cancel")
        {
            await stop.CancelAsync();
            _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => write);
        }
        else
        {
            completion.SetResult(action != "conflict");
            if (action == "conflict")
            {
                _ = await Assert.ThrowsAsync<RejectedException>(() => write);
            }
            else
            {
                await write;
            }
        }

        await scheduler.TickAsync(default);
        var after = schedules.Read();
        Assert.Equal(claim, after.Jobs.Single(j => j.Job.Id == second.Id).Active);
        Assert.Equal(action != "pause", after.Jobs.Single(j => j.Job.Id == first.Id).Active != null);
        Assert.Empty(after.Runs);
        if (adding)
        {
            Assert.False(after.Jobs.Single(j => j.Job.Spec.Name == extra.Name).Job.Spec.Enabled);
        }
    }
}
