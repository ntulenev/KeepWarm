using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.AspNetCore.Http;

using Xunit;

namespace KeepWarm.Tests;

public sealed class ScheduleTests
{
    [Fact]
    public async Task ImportsPausedAndKeepsPrivateFieldsOutOfReportsAsync()
    {
        using var host = new Portal();
        using var client = host.Browser();
        await AuthorizeAsync(client, host);
        var job = new
        {
            name = "Import",
            description = "Readiness check",
            url = "http://127.0.0.1:8080/health?key=private-value",
            method = "GET",
            enabled = true,
            intervalSeconds = 600,
            timeoutSeconds = 5,
            expectedCode = 204
        };
        var preview = await client.PostAsJsonAsync("/api/jobs/preview", new { draft = job });
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        var json = await preview.Content.ReadAsStringAsync();
        Assert.DoesNotContain("private-value", json);
        Assert.Equal(1, JsonSerializer.Deserialize<JsonElement>(json).GetProperty("peak").GetInt32());
        var result = await client.PostAsJsonAsync("/api/configuration", new { format = 1, jobs = new[] { job } });
        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        var file = await client.GetFromJsonAsync<JsonElement>("/api/configuration");
        var draft = Assert.Single(file.GetProperty("jobs").EnumerateArray());
        Assert.False(draft.GetProperty("enabled").GetBoolean());
        Assert.Equal(job.url, draft.GetProperty("url").GetString());
        Assert.Equal(204, draft.GetProperty("expectedCode").GetInt32());
        foreach (var route in new[] { "catalogue", "portals", "runs?includeSummary=true", "runs.csv" })
        {
            var report = await client.GetStringAsync("/api/" + route);
            Assert.DoesNotContain("private-value", report);
        }
    }

    [Fact]
    public async Task ScheduledGetSurvivesSignOutAsync()
    {
        var calls = new TaskCompletionSource<string>();
        await using var target = await Fixture.StartAsync(async context =>
        {
            await context.Response.WriteAsync("private response");
            _ = calls.TrySetResult(context.Request.Path + context.Request.QueryString);
        });
        using var host = new Portal();
        using (var client = host.Browser())
        {
            await AuthorizeAsync(client, host);
            var response = await client.PostAsJsonAsync("/api/jobs", new
            {
                name = "Fixture",
                description = "Warm the exact page",
                method = "GET",
                url = target.Url + "/Cat?hidden=secret",
                intervalSeconds = 10,
                timeoutSeconds = 5,
                enabled = false
            });
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            Assert.False(calls.Task.IsCompleted);
            client.DefaultRequestHeaders.IfMatch.Add(response.Headers.ETag!);
            _ = (await client.PostAsync(response.Headers.Location + "/resume", null))
                .EnsureSuccessStatusCode();
            _ = (await client.DeleteAsync("/api/session")).EnsureSuccessStatusCode();
        }
        Assert.Equal("/Cat?hidden=secret",
            await calls.Task.WaitAsync(TimeSpan.FromSeconds(16)));
        using var browser = host.Browser();
        await AuthorizeAsync(browser, host);
        var page = await browser.GetFromJsonAsync<JsonElement>("/api/dashboard");
        var latest = page.GetProperty("jobs")[0].GetProperty("latest");
        var details = await browser.GetStringAsync("/api/runs/" + latest.GetProperty("id"));
        Assert.Contains("\"code\":200", details);
        Assert.DoesNotContain("secret", details);
        Assert.DoesNotContain("private response", details);
    }

    private static async Task AuthorizeAsync(HttpClient client, Portal host)
    {
        await AccessTests.BootstrapAsync(client);
        _ = (await client.PostAsJsonAsync("/api/session",
            new { loginName = "operator", password = host.Password })).EnsureSuccessStatusCode();
        await AccessTests.BootstrapAsync(client);
    }
}
