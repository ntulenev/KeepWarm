using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Xunit;

namespace KeepWarm.Tests;

public sealed class ApprovalTests
{
    [Fact]
    public async Task ChangedDraftCannotReuseChallengeAsync()
    {
        using var host = new Portal();
        using var client = ControlTests.Agent(host);
        var draft = new
        {
            name = "Fixture",
            description = "Refresh",
            method = "POST",
            url = "http://127.0.0.1:8080/a",
            intervalSeconds = 600,
            timeoutSeconds = 1,
            body = "{}",
            contentType = "application/json",
            enabled = true
        };
        foreach (var invalid in new[]
        {
            draft with { intervalSeconds = 9 }, draft with { body = "{" },
            draft with { method = "PATCH" }, draft with { url = "relative" },
            draft with { description = "   " }
        })
        {
            var response = await client.PostAsJsonAsync("/api/jobs", invalid);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains("errors", await response.Content.ReadAsStringAsync());
        }

        var first = await client.PostAsJsonAsync("/api/jobs", draft);
        Assert.Equal(HttpStatusCode.Conflict, first.StatusCode);
        var message = await first.Content.ReadFromJsonAsync<JsonElement>();
        var token = message.GetProperty("confirmation").GetProperty("token").GetString();
        client.DefaultRequestHeaders.Add("X-Confirmation", token);
        var changed = await client.PostAsJsonAsync("/api/jobs", draft with { body = "[]" });
        Assert.Equal(HttpStatusCode.Conflict, changed.StatusCode);
        Assert.Contains("invalid_confirmation", await changed.Content.ReadAsStringAsync());
        var replay = await client.PostAsJsonAsync("/api/jobs", draft);
        Assert.Equal(HttpStatusCode.Conflict, replay.StatusCode);
        Assert.Equal("[]", await client.GetStringAsync("/api/jobs"));
    }

    [Fact]
    public async Task McpCommandsAndRestShareRevisionsAsync()
    {
        using var host = new Portal();
        using var client = ControlTests.Agent(host);
        client.DefaultRequestHeaders.Add("Accept", "application/json, text/event-stream");
        var call = await client.PostAsJsonAsync("/mcp", new
        {
            jsonrpc = "2.0",
            id = 1,
            method = "tools/call",
            @params = new
            {
                name = "command",
                arguments = new
                {
                    action = "create",
                    draft = new
                    {
                        name = "Agent",
                        description = "Scheduled via MCP",
                        method = "GET",
                        url = "http://127.0.0.1:8080/test",
                        intervalSeconds = 600,
                        timeoutSeconds = 5,
                        enabled = false
                    }
                }
            }
        });
        Assert.Contains("Agent", await call.Content.ReadAsStringAsync());
        var jobs = await client.GetFromJsonAsync<JsonElement>("/api/jobs");
        var id = jobs[0].GetProperty("id").GetGuid();
        client.DefaultRequestHeaders.IfMatch.ParseAdd("\"1\"");
        _ = (await client.PostAsync($"/api/jobs/{id}/resume", null)).EnsureSuccessStatusCode();
        var editor = await client.GetFromJsonAsync<JsonElement>($"/api/jobs/{id}");
        var scheduled = await client.GetFromJsonAsync<JsonElement>("/api/jobs");
        Assert.Equal(scheduled[0].GetProperty("next").GetDateTimeOffset(),
            editor.GetProperty("next").GetDateTimeOffset());
        Assert.Equal(HttpStatusCode.PreconditionFailed,
            (await client.PostAsync($"/api/jobs/{id}/pause", null)).StatusCode);
    }
}
