using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using KeepWarm.Abstractions.Application;
using KeepWarm.Models;

using Microsoft.Extensions.DependencyInjection;

using Xunit;

namespace KeepWarm.Tests;

public sealed class PublicDashboardTests
{
    [Fact]
    public void UptimeRejectsImpossibleSamplesAndOutOfWindowHours()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new Uptime(2, 1));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new Uptime(-1, 0));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new Uptime(0, -1));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new UptimeBucket(default, 24, default));
        Assert.Null(new Uptime().Percentage);
        Assert.Equal(66.67, new Uptime(2, 3).Percentage);
    }

    [Fact]
    public async Task LabelsWithAddressesAreMaskedAndUptimeWeightsIndividualChecksAsync()
    {
        using var host = new Portal();
        using var client = host.Browser();
        client.DefaultRequestHeaders.Authorization = new("Bearer", host.Key);
        var draft = new
        {
            name = "Check https://example.test/secret",
            portal = "www.example.test",
            description = "Private information",
            url = "http://127.0.0.1/health",
            method = "GET",
            intervalSeconds = 600,
            timeoutSeconds = 10,
            enabled = false
        };
        _ = (await client.PostAsJsonAsync("/api/jobs", draft)).EnsureSuccessStatusCode();
        var job = Assert.Single(host.Services.GetRequiredService<ISchedules>().Read().Jobs).Job;
        host.Services.GetRequiredService<ITestArchive>().Buckets =
            [new(job.Id, 0, new(0, 1)), new(job.Id, 23, new(3, 3))];
        var settings = host.Services.GetRequiredService<IPortalSettings>();
        await settings.PublishAsync(new(true, settings.Publication.Version, [PublicListing.Suggest(job)]),
            new("admin:operator"), CancellationToken.None);
        var report = await client.GetFromJsonAsync<JsonElement>("/public/data");
        var entry = Assert.Single(report.GetProperty("jobs").EnumerateArray());
        Assert.Equal("Private job", entry.GetProperty("name").GetString());
        Assert.Equal("Private portal", entry.GetProperty("portal").GetString());
        Assert.Equal("paused", entry.GetProperty("status").GetString());
        Assert.Equal(75, entry.GetProperty("uptime").GetDouble());
        var chart = entry.GetProperty("chart");
        Assert.Equal(0, chart[0].GetDouble());
        Assert.Equal(JsonValueKind.Null, chart[1].ValueKind);
        Assert.Equal(100, chart[23].GetDouble());
        Assert.DoesNotContain("example.test", report.ToString());
        Assert.DoesNotContain("127.0.0.1", report.ToString());
    }

    [Fact]
    public async Task OnlyAnAdministratorCanPreviewAndCommitTheCurrentSelectionAsync()
    {
        using var host = new Portal();
        using var admin = host.Browser();
        using var visitor = host.Browser();
        using var agent = host.Browser();
        agent.DefaultRequestHeaders.Authorization = new("Bearer", host.Key);
        const string control = "/api/settings/dashboard";
        const string preview = control + "/preview";
        var job = new
        {
            name = "Internal",
            portal = "Team",
            description = "Private information",
            url = "http://127.0.0.1/health",
            method = "GET",
            intervalSeconds = 600,
            timeoutSeconds = 5,
            enabled = false
        };
        _ = (await agent.PostAsJsonAsync("/api/jobs", job)).EnsureSuccessStatusCode();
        await AccessTests.BootstrapAsync(admin);
        _ = (await admin.PostAsJsonAsync("/api/session",
            new { loginName = "operator", password = host.Password })).EnsureSuccessStatusCode();
        await AccessTests.BootstrapAsync(admin);
        var options = await admin.GetFromJsonAsync<JsonElement>(control);
        var item = Assert.Single(options.GetProperty("jobs").EnumerateArray());
        Assert.False(item.GetProperty("selected").GetBoolean());
        var id = item.GetProperty("id").GetGuid();
        var version = options.GetProperty("version").GetInt64();
        var listing = new { id, name = "Orders", portal = "Store" };
        var proposed = new { published = true, version, jobs = new[] { listing } };
        Assert.Equal(HttpStatusCode.Forbidden, (await agent.PostAsJsonAsync(preview, proposed)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.PostAsJsonAsync(preview, proposed)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(control,
            new { published = true, proposed.jobs })).StatusCode);
        var response = await admin.PostAsJsonAsync(preview, proposed);
        _ = response.EnsureSuccessStatusCode();
        var sample = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.DoesNotContain("Internal", sample.ToString());
        Assert.DoesNotContain(id.ToString(), sample.ToString());
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync("/public/data")).StatusCode);
        _ = (await admin.PutAsJsonAsync(control, proposed)).EnsureSuccessStatusCode();
        var live = await visitor.GetFromJsonAsync<JsonElement>("/public/data");
        Assert.Equal(sample.GetProperty("jobs").ToString(), live.GetProperty("jobs").ToString());
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await admin.PutAsJsonAsync(control, proposed)).StatusCode);
    }

    [Fact]
    public async Task PublishingDoesNotGrantSessionOrWriteAccessAsync()
    {
        using var host = new Portal();
        using var visitor = host.Browser();
        using var admin = host.Browser();
        const string control = "/api/settings/dashboard";
        var enable = new { published = true };
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync("/public")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync("/public/data")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.PutAsJsonAsync(control, enable)).StatusCode);
        await AccessTests.BootstrapAsync(admin);
        _ = (await admin.PostAsJsonAsync("/api/session",
            new { loginName = "operator", password = host.Password })).EnsureSuccessStatusCode();
        _ = admin.DefaultRequestHeaders.Remove("X-CSRF");
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PutAsJsonAsync(control, enable)).StatusCode);
        await AccessTests.BootstrapAsync(admin);
        Assert.False((await admin.GetFromJsonAsync<JsonElement>(control)).GetProperty("published").GetBoolean());
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(control, new { })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(control, enable)).StatusCode);
        var created = await admin.PostAsJsonAsync("/api/jobs", new
        {
            name = "Check",
            description = "Synthetic probe",
            url = "http://127.0.0.1/health",
            method = "GET",
            enabled = false,
            intervalSeconds = 600,
            timeoutSeconds = 5
        });
        _ = created.EnsureSuccessStatusCode();
        var job = Assert.Single(host.Services.GetRequiredService<ISchedules>().Read().Jobs).Job;
        var selection = new
        {
            published = true,
            version = 1,
            jobs = new[] { new { id = job.Id.Value, name = "Service", portal = "Public" } }
        };
        _ = (await admin.PutAsJsonAsync(control, selection)).EnsureSuccessStatusCode();
        _ = (await visitor.GetAsync("/public")).EnsureSuccessStatusCode();
        _ = Assert.Single((await visitor.GetFromJsonAsync<JsonElement>("/public/data"))
            .GetProperty("jobs").EnumerateArray());
        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.GetAsync("/api/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await visitor.PostAsync("/public/data", null)).StatusCode);
        var dashboard = host.Services.GetRequiredService<IPublicDashboard>();
        var report = await dashboard.ReadAsync(CancellationToken.None);
        Assert.Same(report, await dashboard.ReadAsync(CancellationToken.None));
        _ = (await admin.PutAsJsonAsync(control, new { published = false })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync("/public/data")).StatusCode);
        _ = (await admin.PutAsJsonAsync(control, enable)).EnsureSuccessStatusCode();
        Assert.NotSame(report, await dashboard.ReadAsync(CancellationToken.None));
        _ = Assert.Throws<InvalidFieldException>(() => new PublicStatus("sensitive details"));
    }
}
