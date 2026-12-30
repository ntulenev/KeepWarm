using KeepWarm.Abstractions.Application;
using KeepWarm.Abstractions.Ports;
using KeepWarm.Hosting;
using KeepWarm.InMemory;
using KeepWarm.Logic;
using KeepWarm.Models;
using KeepWarm.Outbound;
using KeepWarm.Persistence;

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Xunit;

namespace KeepWarm.Tests;

public sealed class CompositionTests
{
    [Fact]
    public async Task HostSharesInfrastructureAndScopesExecutionAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration["Database:ConnectionString"] = "Host=unused";
        Composition.Register(builder);
        await using var app = builder.Build();
        var services = app.Services;
        var registry = services.GetRequiredService<IRegistry>();
        Assert.Same(registry, services.GetRequiredService<IWorkerDispatch>());
        Assert.Same(registry, services.GetRequiredService<IScheduleRegistry>());
        Assert.Same(registry, services.GetRequiredService<IPortalRegistry>());
        Assert.Same(registry, services.GetRequiredService<IHistoryBuffer>());
        Assert.Same(registry, services.GetRequiredService<IRegistryView>());
        Assert.Empty(services.GetServices<IPendingMetrics>());
        _ = Assert.Single(typeof(History).GetConstructors());
        Assert.Same(services.GetRequiredService<IMonitoring>(), services.GetRequiredService<IMonitoringReader>());
        var scheduler = Assert.Single(services.GetServices<IScheduler>());
        Assert.Same(scheduler, services.GetRequiredService<IScheduler>());
        var commands = Assert.Single(services.GetServices<ISchedules>());
        Assert.False(typeof(IScheduler).IsAssignableFrom(commands.GetType()));
        Assert.Same(services.GetRequiredService<IPolicy>(), services.GetRequiredService<IConnector>());
        Assert.Same(services.GetRequiredService<IHistory>(), services.GetRequiredService<IMetricPipeline>());
        Assert.Same(services.GetRequiredService<IHistory>(), services.GetRequiredService<IHistoryReader>());
        Assert.Same(services.GetRequiredService<IPortalStore>(), services.GetRequiredService<INotificationOutbox>());
        Assert.Same(services.GetRequiredService<IPortalStore>(), services.GetRequiredService<IReceipts>());
        _ = Assert.Throws<InvalidOperationException>(services.GetRequiredService<IExecutor>);
        using var first = services.CreateScope();
        using var second = services.CreateScope();
        Assert.Same(first.ServiceProvider.GetRequiredService<IDatabasePool>(),
            second.ServiceProvider.GetRequiredService<IDatabasePool>());
        Assert.NotSame(first.ServiceProvider.GetRequiredService<IExecutor>(),
            second.ServiceProvider.GetRequiredService<IExecutor>());
    }

    [Fact]
    public void HistoryValidatesDependenciesBeforeCreatingItsWriter()
    {
        var clock = new Clock();
        var registry = new Registry(clock, Options.Create(new Limits()));
        var archive = new TestArchive(registry);
        _ = Assert.Throws<ArgumentNullException>("registry",
            () => new History(null!, archive, clock, archive));
        _ = Assert.Throws<ArgumentNullException>("archive",
            () => new History(registry, null!, clock, archive));
        _ = Assert.Throws<ArgumentNullException>("clock",
            () => new History(registry, archive, null!, archive));
        _ = Assert.Throws<ArgumentNullException>("monitoring",
            () => new History(registry, archive, clock, null!));
    }

    [Fact]
    public async Task HistoryPipelineWritesFromTheSameBufferAsReportsAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration["Database:ConnectionString"] = "Host=unused";
        Composition.Register(builder);
        _ = builder.Services.AddSingleton<ITestArchive, TestArchive>();
        _ = builder.Services.AddSingleton<IArchive>(sp =>
            sp.GetRequiredService<ITestArchive>());
        await using var app = builder.Build();
        var services = app.Services;
        var pipeline = services.GetRequiredService<IMetricPipeline>();
        var reader = services.GetRequiredService<IHistoryReader>();
        var schedules = services.GetRequiredService<IScheduleRegistry>();
        var workers = services.GetRequiredService<IWorkerDispatch>();
        var archive = services.GetRequiredService<ITestArchive>();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await pipeline.InitializeAsync(deadline.Token);

        var job = new Definition(new(Guid.NewGuid()), new(1),
            new(new("Fixture"), new("Test schedule"), new("https://example.test/"),
                new(600), new(10), true, new("GET", null, null)));
        schedules.Publish(job.Id, job);
        Assert.NotNull(schedules.Dispatch(job.Id));
        var attempt = await workers.TakeAsync(deadline.Token);
        workers.Finish(attempt, new(200, null, 2));
        Assert.Equal(1, reader.Status.Pending);

        var writing = pipeline.DrainAsync(deadline.Token);
        await deadline.CancelAsync();
        await writing;
        Assert.Equal(attempt.Id, Assert.Single(archive.Writes));
        Assert.Equal(0, reader.Status.Pending);
    }

    [Fact]
    public async Task PortalOperationsValidateBeforeChangingLiveStateAsync()
    {
        var clock = new Clock();
        var registry = new Registry(clock, Options.Create(new Limits()));
        using var settings = new PortalSettings(registry, new TestArchive(registry),
            Options.Create(new AlertDelivery()));
        var token = CancellationToken.None;
        var end = clock.Now.AddHours(1);
        await settings.InitializeAsync(token);
        Assert.False(settings.Configured);
        var rejected = await Assert.ThrowsAsync<RejectedException>(() => settings.AlertsAsync(new(true, new(3)), AuditActor.System, token));
        Assert.Equal("webhook_missing", rejected.Code.Value);
        _ = await Assert.ThrowsAsync<InvalidFieldException>(() => settings.AlertsAsync(new(false, new(0)), AuditActor.System, token));
        await settings.AlertsAsync(new(false, new(3)), AuditActor.System, token);
        Assert.False((await settings.AlertsAsync(token)).Enabled);
        _ = await Assert.ThrowsAsync<RejectedException>(() => settings.MaintainAsync(default, new(null, end), AuditActor.System, token));
        var job = new Definition(new(Guid.NewGuid()), new(1),
            new(new("Fixture"), new("Test schedule"), new("https://example.test"),
                new(600), new(10), true, new("GET", null, null)));
        registry.Publish(job.Id, job);
        _ = await Assert.ThrowsAsync<InvalidFieldException>(() =>
            settings.MaintainAsync(default, new(end, end), AuditActor.System, token));
        clock.Advance(63);
        await settings.MaintainAsync(default, new(null, null, 1), AuditActor.System, token);
        var relative = Assert.Single(registry.Read().Windows);
        Assert.Equal(clock.Now, relative.Starts);
        Assert.Equal(clock.Now.AddMinutes(1), relative.Ends);
        _ = await Assert.ThrowsAsync<InvalidFieldException>(() =>
            settings.MaintainAsync(default, new(null, end, 2), AuditActor.System, token));
        _ = await Assert.ThrowsAsync<InvalidFieldException>(() =>
            settings.MaintainAsync(default, new(null, null, 0), AuditActor.System, token));
        Assert.Equal(relative, Assert.Single(registry.Read().Windows));
        await settings.MaintainAsync(default, new(null, end), AuditActor.System, token);
        Assert.Equal(end, Assert.Single(registry.Read().Windows).Ends);
        await settings.MaintainAsync(default, new(null, null), AuditActor.System, token);
        Assert.Empty(registry.Read().Windows);
    }
}
