using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using KeepWarm.Abstractions.Application;
using KeepWarm.Abstractions.Ports;
using KeepWarm.Hosting;
using KeepWarm.Models;
using KeepWarm.Outbound;
using KeepWarm.Persistence;
using KeepWarm.Transport;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Xunit;

namespace KeepWarm.Tests;

public sealed class CertificateAlertTests
{
    [Fact]
    public void ExpiryBoundariesAreExactAndEscalationIsOneWay()
    {
        var job = Site();
        var policy = new RiskPolicy(new(1), 30, 7, 3);
        var now = DateTimeOffset.UtcNow;
        var warning = now.AddDays(30);
        var urgent = now.AddDays(7);
        CertificateAlert? Evaluate(DateTimeOffset expires, DeliveryKind? prior = null)
        {
            return CertificateAlert.Evaluate(job, policy, expires, now, prior);
        }

        Assert.Null(Evaluate(warning.AddTicks(1)));
        Assert.Equal(DeliveryKind.CertificateWarning, Evaluate(warning)!.Item.Kind);
        Assert.Null(Evaluate(warning, DeliveryKind.CertificateWarning));
        Assert.Null(Evaluate(urgent.AddTicks(1), DeliveryKind.CertificateWarning));
        Assert.Equal(DeliveryKind.CertificateUrgent, Evaluate(urgent, DeliveryKind.CertificateWarning)!.Item.Kind);
        Assert.Equal(DeliveryKind.CertificateUrgent, Evaluate(urgent)!.Item.Kind);
        Assert.Null(Evaluate(warning, DeliveryKind.CertificateUrgent));
        Assert.Null(Evaluate(now, DeliveryKind.CertificateUrgent));
        Assert.Null(CertificateAlert.Evaluate(Site(false), policy, urgent, now, null));
        Assert.Null(CertificateAlert.Evaluate(Site(true, "http://example.test/"), policy, urgent, now, null));
        _ = Assert.Throws<InvalidFieldException>(() => Evaluate(now, DeliveryKind.Opened));
        var settings = new AlertPreferences(false, new(3), Certificates: true);
        _ = Assert.Throws<RejectedException>(() => settings.ValidateDelivery(false));
        settings.ValidateDelivery(true);
    }

    [Fact]
    public async Task AdminCanOptInIndependentlyAndLegacyClientsPreserveTheSwitchAsync()
    {
        using var host = new Portal();
        using var target = new ChannelFixture();
        using var configured = host.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            _ = services.AddSingleton<IHttpClientFactory>(target);
            _ = services.Configure<WebhookOptions>(options => options.Endpoint = new Uri("https://hook.example.test/"));
        }));
        using var client = configured.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        const string route = "/api/settings/alerts";
        var update = new { enabled = false, threshold = 3, certificates = true };
        using var robot = ControlTests.Agent(host);
        Assert.Equal(HttpStatusCode.Forbidden, (await robot.PutAsJsonAsync(route, update)).StatusCode);
        await AccessTests.BootstrapAsync(client);
        _ = (await client.PostAsJsonAsync("/api/session",
            new { loginName = "operator", password = host.Password })).EnsureSuccessStatusCode();
        await AccessTests.BootstrapAsync(client);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync(route, update)).StatusCode);
        _ = (await client.PutAsJsonAsync(route, new { enabled = false, threshold = 5 })).EnsureSuccessStatusCode();
        var result = await client.GetFromJsonAsync<JsonElement>(route);
        Assert.True(result.GetProperty("certificates").GetBoolean());
        Assert.False(result.GetProperty("enabled").GetBoolean());
        Assert.Equal(5, result.GetProperty("threshold").GetInt32());
    }

    [PostgresFact]
    public async Task VerifiedExpirySurvivesRestartEscalatesAndRearmsOnRenewalAsync()
    {
        var token = CancellationToken.None;
        await using var pool = await LocalDatabase.CreatePoolAsync();
        var storage = new Postgres(pool);
        _ = await storage.LoadAsync(token);
        var settings = new PortalStore(pool);
        var store = new CertificateAlertsStore(pool);
        var archive = new Archive(pool);
        using var host = new Portal();
        var service = host.Services.GetRequiredService<ISchedules>();
        var registry = host.Services.GetRequiredService<IRegistry>();
        var job = Site();
        Assert.True(await storage.CommitAsync(null, job, AuditActor.System, new("create"), token));
        registry.Publish(job.Id, job);
        var now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        Task RecordAsync(int minutes, int days)
        {
            var time = now.AddMinutes(-minutes);
            var run = Run.Create(job, new(Guid.NewGuid()), time, time)
                .Complete(time, new(200, null, 2) { CertificateExpires = now.AddDays(days) });
            return archive.AppendAsync([run], token);
        }

        using var target = new ChannelFixture();
        var channel = new WebhookOptions { Endpoint = new Uri("https://hook.example.test/") };
        var delivery = TestDelivery.Create(target, Options.Create(channel), Options.Create(new MessagingOptions()),
            settings, TimeProvider.System);
        var logger = host.Services.GetRequiredService<ILogger<CertificateAlerts>>();
        using var worker = new CertificateAlerts(service, store, delivery, TimeProvider.System, logger);
        Assert.False((await settings.AlertsAsync(token)).Certificates);
        await RecordAsync(55, 10);
        await worker.InspectAsync(token);
        Assert.Empty(target.Requests);
        await settings.AlertsAsync(new(false, new(3), Certificates: true), AuditActor.System, token);
        await settings.AlertsAsync(new(false, new(4)), AuditActor.System, token);
        Assert.True((await settings.AlertsAsync(token)).Certificates);
        var quiet = service.Read() with { Windows = [new(job.Spec.Portal, now.AddMinutes(-1), now.AddHours(1))] };
        Assert.Empty(await store.DueAsync(quiet, token));
        await worker.InspectAsync(token);
        var first = Assert.Single(target.Requests);
        Assert.Contains("tls_warning", first.Payload);
        Assert.Contains(job.Id.Value.ToString(), first.Payload);
        Assert.DoesNotContain("example.test", first.Payload);
        _ = await storage.LoadAsync(token);
        using var restarted = new CertificateAlerts(service, new CertificateAlertsStore(pool),
            delivery, TimeProvider.System, logger);
        await RecordAsync(45, 10);
        await restarted.InspectAsync(token);
        _ = Assert.Single(target.Requests);
        await settings.SaveRisksAsync(new(new(2), 30, 11, 3), AuditActor.System, token);
        await restarted.InspectAsync(token);
        await restarted.InspectAsync(token);
        Assert.Equal(2, target.Requests.Count);
        Assert.Contains("tls_urgent", target.Requests.Last().Payload);
        var filter = new RunQuery(job.Id.Value, null, null, null, null, null, null)
            .Filter(DateTimeOffset.UtcNow.AddSeconds(1));
        var timeline = await archive.TimelineAsync(filter, token);
        Assert.Equal(2, timeline.Total);
        Assert.Equal(0, timeline.Opened);
        Assert.Empty(timeline.Active);
        Assert.All(timeline.Items, item => Assert.Equal("accepted", Assert.Single(item.Channels).Outcome.Value));

        await RecordAsync(35, 18);
        var stale = Assert.Single(await store.DueAsync(service.Read(), token));
        await RecordAsync(25, 85);
        Assert.False(await store.ClaimAsync(stale, token));
        Assert.Empty(await store.DueAsync(service.Read(), token));
        await RecordAsync(15, 2);
        var next = Assert.Single(await store.DueAsync(service.Read(), token));
        Assert.Equal(DeliveryKind.CertificateUrgent, next.Item.Kind);
        await settings.AlertsAsync(new(false, new(3), Certificates: false), AuditActor.System, token);
        Assert.False(await store.ClaimAsync(next, token));
        await settings.AlertsAsync(new(false, new(3), Certificates: true), AuditActor.System, token);
        var claims = await Task.WhenAll(store.ClaimAsync(next, token), store.ClaimAsync(next, token));
        _ = Assert.Single(claims, value => value);
        Assert.Empty(await store.DueAsync(service.Read(), token));
        Assert.Equal(1, (await settings.AlertsAsync(token)).Failed);
        _ = await archive.PurgeAsync(now.AddMinutes(1), token);
        Assert.Empty((await archive.TimelineAsync(filter, token)).Items);
        await RecordAsync(5, 2);
        Assert.Empty(await store.DueAsync(service.Read(), token));
    }

    private static Definition Site(bool enabled = true, string url = "https://example.test/?private=hidden") =>
        new(new(Guid.NewGuid()), new(1), new(new("Front"), new("Probe"), new(url), new(600), new(10),
            enabled, new("GET", null, null), new("Shop")));
}
