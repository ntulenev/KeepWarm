using KeepWarm.Abstractions.Application;
using KeepWarm.Abstractions.Ports;
using KeepWarm.Hosting;
using KeepWarm.Logic;
using KeepWarm.Models;
using KeepWarm.Outbound;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Xunit;

namespace KeepWarm.Tests;

public sealed class MonitoringWorkerTests
{
    [Fact]
    public async Task ResumingUsesTheIndependentAlertSwitchAndRecordsCleanShutdownAsync()
    {
        using var host = new Portal();
        var services = host.Services;
        var registry = services.GetRequiredService<IRegistry>();
        var archive = new TestArchive(registry);
        using var settings = new PortalSettings(registry, archive,
            Options.Create(new AlertDelivery { Configured = true }));
        var store = new TestMonitoringStore();
        var monitoring = new Monitoring(store);
        var started = DateTimeOffset.UtcNow.AddMinutes(-2);
        var token = CancellationToken.None;
        _ = await monitoring.ObserveAsync(started, started, false, null, token);
        var delivered = new TaskCompletionSource<DeliveryMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var sender = new StubSender(DeliveryChannel.Webhook, (message, _) =>
        {
            delivered.SetResult(message);
            return Task.FromResult(true);
        });
        var receipts = new ReceiptLog();
        var channels = new Delivery([sender], receipts, TimeProvider.System);
        using var worker = new MonitoringWorker(new Monitoring(store), services.GetRequiredService<ISchedules>(),
            services.GetRequiredService<IHistoryReader>(), settings, channels, TimeProvider.System,
            services.GetRequiredService<ILogger<MonitoringWorker>>());
        await settings.AlertsAsync(new(false, new(3), Resumed: true), AuditActor.System, token);
        await worker.StartAsync(token);
        var sent = await delivered.Task.WaitAsync(TimeSpan.FromSeconds(10), token);
        Assert.Equal(DeliveryKind.Resumed, sent.Item.Kind);
        Assert.Equal(sent.Item, receipts.Reserved);
        Assert.Equal(started, sent.Webhook.GetProperty("from").GetDateTimeOffset());
        await worker.StopAsync(token);
        Assert.True((await store.LoadAsync(started, token))!.Stopped);
    }
}
