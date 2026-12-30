using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using KeepWarm.Abstractions.Application;

using Microsoft.Extensions.DependencyInjection;

using Xunit;

namespace KeepWarm.Tests;

public sealed class RouteTests
{
    [Fact]
    public async Task ReadTokenCanFilterSchedulesAndReadReportsWithoutEditingAsync()
    {
        using var host = new Portal();
        using var client = ControlTests.Agent(host);
        var draft = new
        {
            name = "Probe",
            description = "Refresh products",
            url = "http://127.0.0.1:8080/status",
            method = "GET",
            portal = "Orders",
            enabled = false,
            intervalSeconds = 600,
            timeoutSeconds = 5
        };
        var created = await client.PostAsJsonAsync("/api/jobs", draft);
        _ = created.EnsureSuccessStatusCode();
        var job = created.Headers.Location!.ToString();
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        client.DefaultRequestHeaders.Authorization = new("Bearer", host.Reader);
        var jobs = await client.GetFromJsonAsync<JsonElement>(
            "/api/jobs?portal=Orders&method=GET&enabled=false&outcome=never&search=PRODUCTS");
        Assert.Equal("Probe", Assert.Single(jobs.EnumerateArray()).GetProperty("name").GetString());
        foreach (var filter in new[] { "portal=Other", "method=PUT", "enabled=true", "outcome=failure", "search=absent" })
        {
            Assert.Equal("[]", await client.GetStringAsync("/api/jobs?" + filter));
        }

        foreach (var route in new[] { "changes", "catalogue", "dashboard", "runs", "runs.csv", "portals" })
        {
            _ = (await client.GetAsync("/api/" + route)).EnsureSuccessStatusCode();
        }

        var scoped = await client.GetFromJsonAsync<JsonElement>($"/api/dashboard?jobId={id}&portal=Orders");
        _ = Assert.Single(scoped.GetProperty("jobs").EnumerateArray());
        var other = await client.GetFromJsonAsync<JsonElement>($"/api/catalogue?jobId={id}&portal=Other");
        Assert.Empty(other.GetProperty("jobs").EnumerateArray());
        var absent = await client.GetFromJsonAsync<JsonElement>($"/api/catalogue?jobId={Guid.NewGuid()}");
        Assert.Empty(absent.GetProperty("jobs").EnumerateArray());
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(job)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync(job)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/jobs", draft)).StatusCode);
        foreach (var action in new[] { "pause", "resume", "run" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync(job + "/" + action, null)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/settings/history")).StatusCode);
        client.DefaultRequestHeaders.Add("Origin", "https://example.test");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/jobs")).StatusCode);
        _ = client.DefaultRequestHeaders.Remove("Origin");
        client.DefaultRequestHeaders.Add("Origin", "https://localhost");
        _ = (await client.GetAsync("/api/jobs")).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task AdministratorChangesRequireCurrentRetentionAndExplicitConfirmationAsync()
    {
        using var host = new Portal();
        using var client = host.Browser();
        await AccessTests.BootstrapAsync(client);
        var login = new { loginName = "operator", password = host.Password };
        _ = (await client.PostAsJsonAsync("/api/session", login)).EnsureSuccessStatusCode();
        await AccessTests.BootstrapAsync(client);
        const string history = "/api/settings/history";
        var preview = await client.GetFromJsonAsync<JsonElement>(history + "?days=3");
        Assert.Equal(7, preview.GetProperty("expected").GetInt32());
        Assert.Equal(0, preview.GetProperty("count").GetInt64());
        Assert.Equal(TimeSpan.Zero, preview.GetProperty("cutoff").GetDateTimeOffset().Offset);
        Assert.Equal(3, preview.EnumerateObject().Count());
        var change = new { days = 3, expected = 7, confirmed = false };
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(history, change)).StatusCode);
        var confirmed = change with { confirmed = true };
        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync(history, confirmed)).StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await client.PutAsJsonAsync(history, confirmed)).StatusCode);
        var current = await client.GetFromJsonAsync<JsonElement>(history);
        Assert.Equal(3, current.GetProperty("expected").GetInt32());
        const string alerts = "/api/settings/alerts";
        var settings = await client.GetFromJsonAsync<JsonElement>(alerts);
        Assert.False(settings.GetProperty("configured").GetBoolean());
        var rule = new { enabled = false, threshold = 3 };
        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync(alerts, rule)).StatusCode);
        var invalid = await client.PutAsJsonAsync(alerts, rule with { threshold = 0 });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        var missing = await client.PutAsJsonAsync(alerts, rule with { enabled = true });
        Assert.Equal(HttpStatusCode.Conflict, missing.StatusCode);
        var window = new { portal = "Missing", durationMinutes = 10 };
        var maintenance = await client.PutAsJsonAsync("/api/settings/maintenance", window);
        Assert.Equal(HttpStatusCode.NotFound, maintenance.StatusCode);
    }

    [Fact]
    public async Task ReadinessReflectsCleanupFailureAndRecoveryAsync()
    {
        using var host = new Portal();
        using var client = host.Browser();
        var pipeline = host.Services.GetRequiredService<IMetricPipeline>();
        var archive = host.Services.GetRequiredService<ITestArchive>();
        archive.Offline = true;
        await pipeline.CleanAsync(CancellationToken.None);
        var failed = await client.GetAsync("/ready");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
        Assert.False((await failed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("cleanup").GetBoolean());
        _ = (await client.GetAsync("/health")).EnsureSuccessStatusCode();
        archive.Offline = false;
        await pipeline.CleanAsync(CancellationToken.None);
        var recovered = await client.GetFromJsonAsync<JsonElement>("/ready");
        Assert.True(recovered.GetProperty("cleanup").GetBoolean());
    }
}
