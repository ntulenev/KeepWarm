using KeepWarm.Abstractions.Ports;
using KeepWarm.Hosting;
using KeepWarm.InMemory;
using KeepWarm.Logic;
using KeepWarm.Models;
using KeepWarm.Outbound;
using KeepWarm.Transport;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Xunit;

namespace KeepWarm.Tests;

public sealed class SchedulerReliabilityTests
{
    [Fact]
    public async Task InternationalPathWorksForManualScheduledAndSkippedRunsAsync()
    {
        var clock = new Clock();
        var options = Options.Create(new Limits());
        var registry = new Registry(clock, options);
        var storage = new TestStorage();
        using var schedules = new Schedules(registry, storage, new FixturePolicy(), options);
        var spec = Parse("http://127.0.0.1/" + new string('é', 400) + "?hidden=1");
        Assert.True(spec.Target.Safe.Length > 2048);
        _ = await schedules.ExecuteAsync(Create(spec), CancellationToken.None);
        Assert.Equal(1, storage.Commits);
        var id = Assert.Single(registry.Read().Jobs).Job.Id;
        Assert.NotNull(registry.Dispatch(id));
        var manual = await registry.TakeAsync(CancellationToken.None);
        clock.Advance(600);
        _ = registry.Dispatch();
        registry.Finish(manual, new(200, null, 2));
        clock.Advance(600);
        _ = registry.Dispatch();
        registry.Finish(await registry.TakeAsync(CancellationToken.None), new(200, null, 2));
        Assert.Equal(3, registry.Read().Runs.Length);
        Assert.All(registry.Read().Runs, run => Assert.DoesNotContain("hidden", run.Url.Value));
        Assert.Equal(spec.Target.Safe, new RedactedUrl(spec.Target.Safe).Value);
        _ = Assert.Throws<InvalidFieldException>(() => new RequestTarget(spec.Target.Safe));
    }

    [Theory]
    [InlineData("create", 2)]
    [InlineData("resume", 2)]
    [InlineData("edit", 2)]
    [InlineData("create", 1300)]
    public async Task SlowCommitPreservesTheAgreedFirstSlotAsync(string action, int seconds)
    {
        var clock = new Clock();
        var options = Options.Create(new Limits { StaggerSeconds = 20 });
        var registry = new Registry(clock, options);
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var storage = new TestStorage { Write = gate.Task };
        using var schedules = new Schedules(registry, storage, new FixturePolicy(), options);
        var spec = Parse("http://127.0.0.1/");
        var prior = new Definition(new(Guid.NewGuid()), new(1), spec with { Name = new("Previous") });
        registry.Publish(prior.Id, prior);
        var command = Create(spec);
        if (action != "create")
        {
            var existing = new Definition(new(Guid.NewGuid()), new(1),
                spec with { Enabled = action == "edit", Interval = new(action == "edit" ? 300 : 600) });
            registry.Publish(existing.Id, existing);
            command = new Change(new(action), existing.Id, existing.Revision,
                action == "edit" ? spec : null, command.Actor, command.Fingerprint,
                null, null, null, AuditActor.System);
        }

        clock.Advance(19);
        var pending = schedules.ExecuteAsync(command, CancellationToken.None);
        Assert.Equal(1, storage.Commits);
        clock.Advance(seconds);
        gate.SetResult(true);
        var job = (await pending).View!;
        Assert.Equal(DateTimeOffset.UnixEpoch.AddSeconds(620), job.Next);
        Assert.Equal(job.Job.FirstExpected, job.Next);
        if (seconds == 2)
        {
            clock.Now = job.Next!.Value.AddSeconds(-1);
            Assert.False(WarmingStatus.Inspect(job, registry.Read(), null, true).Attention);
            clock.Advance(1);
        }

        _ = registry.Dispatch();
        var snapshot = registry.Read();
        var active = snapshot.Jobs.Single(j => j.Job.Id == job.Job.Id).Active;
        Assert.Equal(seconds == 2 ? job.Next : job.Next!.Value.AddSeconds(600), active!.Due);
        Assert.Equal(seconds == 2 ? 0 : 1, snapshot.Runs.Count(r => r.JobId == job.Job.Id));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task HostedWorkerKeepsBothJobsRunningAsync(bool includeLongPath)
    {
        var clock = new Clock();
        var options = Options.Create(new Limits { Workers = 2 });
        var registry = new Registry(clock, options);
        var archive = new TestArchive(registry);
        using var history = new History(registry, archive, clock, archive);
        using var portals = new PortalSettings(registry, archive, Options.Create(new AlertDelivery()));
        var scheduler = new Scheduler(registry, new TestStorage(), options, history, portals);
        var first = new Definition(new(Guid.NewGuid()), new(1),
            Parse("https://example.test/" + new string('é', includeLongPath ? 400 : 1)));
        var other = new Definition(new(Guid.NewGuid()), new(1),
            Parse("https://other.example.test/") with { Name = new("Unrelated") });
        registry.Publish(first.Id, first);
        registry.Publish(other.Id, other);
        using var transport = new StubTransport((_, _) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)));
        using var services = new ServiceCollection().AddLogging()
            .AddSingleton<IExecutor>(new Executor(transport, options, clock)).BuildServiceProvider();
        using var worker = new Worker(scheduler, registry, services.GetRequiredService<IServiceScopeFactory>(),
            options, clock, services.GetRequiredService<ILogger<Worker>>());
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await worker.StartAsync(stop.Token);
        try
        {
            clock.Advance(600);
            while (registry.Read().Heartbeat != clock.Now)
            {
                await Task.Delay(20, stop.Token);
            }

            clock.Advance(600);
            while (registry.Read().Runs.Length < 4)
            {
                await Task.Delay(20, stop.Token);
            }

            var snapshot = registry.Read();
            Assert.True(SchedulerHealth.Inspect(snapshot).Responsive);
            Assert.Equal(2, snapshot.Runs.Count(r => r.JobId == other.Id));
            Assert.False(worker.ExecuteTask!.IsCompleted);
        }
        finally
        {
            await worker.StopAsync(stop.Token);
        }

        Assert.False(worker.ExecuteTask!.IsFaulted);
    }

    private static JobSpec Parse(string url) =>
        new Draft("Review", "Example", url, "GET", 600, 10, true, null, null).Parse();

    private static Change Create(JobSpec spec) => new(new("create"), null, null, spec,
        new("agent:operator"), new(new string('F', 64)), null, null, null, AuditActor.System);
}
