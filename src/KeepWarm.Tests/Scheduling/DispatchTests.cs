using KeepWarm.InMemory;
using KeepWarm.Logic;
using KeepWarm.Models;

using Microsoft.Extensions.Options;

using Xunit;

namespace KeepWarm.Tests;

public sealed class DispatchTests
{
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
        using var history = new History(registry, archive, clock);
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
        Change command = new(adding ? "create" : "pause",
            adding ? null : first.Id, adding ? null : first.Revision,
            adding ? extra : null, "operator", "test", null, null, null, "test");
        var write = action == "import"
            ? schedules.ImportAsync([extra], "test", stop.Token)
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
