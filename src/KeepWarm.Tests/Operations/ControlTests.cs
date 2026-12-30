using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Xunit;

namespace KeepWarm.Tests;

public sealed class ControlTests
{
    [Theory]
    [InlineData("GET")]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    public async Task OutboundRequestRequiresMatchingApprovalAsync(string method)
    {
        var received = new ConcurrentQueue<string>();
        await using var target = await Fixture.StartAsync(async ctx =>
        {
            using var body = new StreamReader(ctx.Request.Body);
            received.Enqueue(ctx.Request.Method + " " + ctx.Request.Path +
                ctx.Request.QueryString + " " + await body.ReadToEndAsync());
            ctx.Response.StatusCode = 204;
        });
        using var host = new Portal();
        using var client = Agent(host);
        var text = method is "POST" or "PUT" ? /*lang=json,strict*/ "{\"field\":42}" : null;
        var draft = new
        {
            name = "Alpha",
            description = "Warm a fixture",
            method,
            url = target.Url + "/Cat?x=ABC&z=2",
            intervalSeconds = 10,
            timeoutSeconds = 1,
            body = text,
            contentType = text == null ? null : "application/json",
            enabled = false
        };
        var created = await client.PostAsJsonAsync("/api/jobs", draft);
        _ = created.EnsureSuccessStatusCode();
        var job = created.Headers.Location!;
        var run = job + "/run";
        Assert.Equal((HttpStatusCode)428, (await client.PostAsync(run, null)).StatusCode);
        client.DefaultRequestHeaders.IfMatch.Add(created.Headers.ETag!);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PutAsJsonAsync(job, draft with { description = " " })).StatusCode);
        client.DefaultRequestHeaders.Add("Idempotency-Key", Guid.NewGuid().ToString());
        if (method != "GET")
        {
            await ChallengeAsync(client, HttpMethod.Post, run);
            if (method == "DELETE")
            {
                Assert.Equal(HttpStatusCode.BadRequest,
                    (await client.PostAsync(run, null)).StatusCode);
                await ChallengeAsync(client, HttpMethod.Post, run);
                client.DefaultRequestHeaders.Add("X-Job-Name", draft.name);
            }
        }
        Assert.Empty(received);
        var accepted = await client.PostAsync(run, null);
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        Assert.Equal(accepted.Headers.Location,
            (await client.PostAsync(run, null)).Headers.Location);
        for (var i = 0; i < 100; i++)
        {
            var state = await client.GetStringAsync(accepted.Headers.Location);
            if (state.Contains("success", StringComparison.Ordinal))
            {
                break;
            }

            await Task.Delay(20);
        }
        Assert.Equal(method + " /Cat?x=ABC&z=2 " + text, Assert.Single(received));
        _ = client.DefaultRequestHeaders.Remove("X-Confirmation");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.DeleteAsync(job)).StatusCode);
        _ = client.DefaultRequestHeaders.Remove("Idempotency-Key");
        await ChallengeAsync(client, HttpMethod.Delete, job.ToString());
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(job)).StatusCode);
        _ = Assert.Single(received);
        var record = await client.GetStringAsync(accepted.Headers.Location);
        Assert.DoesNotContain("ABC", record);
        Assert.DoesNotContain("field", record);
    }

    [Fact]
    public async Task McpIsBearerOnlyAndExposesOperationsAsync()
    {
        using var host = new Portal();
        using var client = host.Browser();
        client.DefaultRequestHeaders.Add("Accept", "application/json, text/event-stream");
        var request = new { jsonrpc = "2.0", id = 1, method = "tools/list" };
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/mcp", request)).StatusCode);
        client.DefaultRequestHeaders.Authorization = new("Bearer", host.Key);
        var response = await client.PostAsJsonAsync("/mcp", request);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("command", body);
        Assert.Contains("history", body);
        var call = await client.PostAsJsonAsync("/mcp", new
        {
            jsonrpc = "2.0",
            id = 2,
            method = "tools/call",
            @params = new { name = "jobs", arguments = new { } }
        });
        Assert.Contains("instance", (await call.Content.ReadAsStringAsync()).ToLowerInvariant());
    }

    internal static HttpClient Agent(Portal host)
    {
        var client = host.Browser();
        client.DefaultRequestHeaders.Authorization = new("Bearer", host.Key);
        return client;
    }

    private static async Task ChallengeAsync(HttpClient client, HttpMethod method, string path)
    {
        _ = client.DefaultRequestHeaders.Remove("X-Confirmation");
        var challenge = await client.SendAsync(new HttpRequestMessage(method, path));
        Assert.Equal(HttpStatusCode.Conflict, challenge.StatusCode);
        var body = await challenge.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("confirmation_required", body.GetProperty("code").GetString());
        client.DefaultRequestHeaders.Add("X-Confirmation",
            body.GetProperty("confirmation").GetProperty("token").GetString());
    }
}
