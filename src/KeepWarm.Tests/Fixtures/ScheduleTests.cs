using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;
using KeepWarm.Outbound;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Xunit;

namespace KeepWarm.Tests;

public sealed class ScheduleTests
{
    [Fact]
    public async Task ScheduledGetSurvivesSignOutAsync()
    {
        var calls = new TaskCompletionSource<string>();
        await using var target = await Fixture.StartAsync(async context =>
        {
            await context.Response.WriteAsync("private response");
            calls.TrySetResult(context.Request.Path + context.Request.QueryString);
        });
        using var host = new Portal();
        using (var client = host.Browser())
        {
            await AuthorizeAsync(client, host);
            var response = await client.PostAsJsonAsync("/api/jobs", new
            {
                name = "Fixture", description = "Warm the exact page", method = "GET",
                url = target.Url + "/Cat?hidden=secret", intervalSeconds = 10,
                timeoutSeconds = 5, enabled = false
            });
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            Assert.False(calls.Task.IsCompleted);
            client.DefaultRequestHeaders.IfMatch.Add(response.Headers.ETag!);
            (await client.PostAsync(response.Headers.Location + "/resume", null))
                .EnsureSuccessStatusCode();
            (await client.DeleteAsync("/api/session")).EnsureSuccessStatusCode();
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
        (await client.PostAsJsonAsync("/api/session",
            new { loginName = "operator", password = host.Password })).EnsureSuccessStatusCode();
        await AccessTests.BootstrapAsync(client);
    }
}
