using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using KeepWarm.Models;

using Microsoft.Extensions.DependencyInjection;

using Xunit;

namespace KeepWarm.Tests;

public sealed class AgentReportTests
{
    [Fact]
    public async Task HistoryAndCsvFollowTheSameCursorAndPortalAsync()
    {
        using var host = new Portal();
        using var client = ControlTests.Agent(host);
        var job = Seed(host);
        var first = await CallAsync(client, "history", new { jobId = job.Id.Value, portal = "Shop", code = 503 });
        Assert.Equal(100, first.GetProperty("items").GetArrayLength());
        var second = await CallAsync(client, "history", new
        {
            jobId = job.Id.Value,
            portal = "Shop",
            code = 503,
            from = first.GetProperty("from"),
            to = first.GetProperty("to"),
            cursor = first.GetProperty("cursor")
        });
        var tail = Assert.Single(second.GetProperty("items").EnumerateArray());
        var runId = tail.GetProperty("id").GetGuid();
        var ids = first.GetProperty("items").EnumerateArray().Select(row => row.GetProperty("id").GetGuid());
        Assert.DoesNotContain(runId, ids);
        var detail = await CallAsync(client, "history", new { runId });
        Assert.Equal(runId, Assert.Single(detail.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        var csv = await client.GetStringAsync("/api/runs.csv?window=7d&portal=Shop&code=503");
        Assert.Equal(102, csv.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.DoesNotContain("private", csv);
        var page = await client.GetFromJsonAsync<JsonElement>("/api/runs?window=7d&includeSummary=true&portal=Shop");
        var choice = Assert.Single(page.GetProperty("summary").GetProperty("filters").EnumerateArray());
        Assert.True(choice.GetProperty("removed").GetBoolean());
        Assert.Equal(job.Id.Value, choice.GetProperty("id").GetGuid());
        var run = await client.GetFromJsonAsync<JsonElement>($"/api/runs/{runId}");
        Assert.True(run.GetProperty("removed").GetBoolean());
    }

    [Fact]
    public async Task ReportsSeparateEmptyAndPartialRangesFromFailureGroupsAsync()
    {
        using var host = new Portal();
        using var client = ControlTests.Agent(host);
        var empty = await CallAsync(client, "weekly_summary", new { portal = "Empty" });
        Assert.Equal(0, empty.GetProperty("totals").GetProperty("manual").GetInt32());
        var job = Seed(host);
        var filter = new { jobId = job.Id.Value, portal = "Shop" };
        var warming = await CallAsync(client, "warming_status", filter);
        Assert.Equal(0, warming.GetProperty("slots").GetProperty("eligible").GetInt32());
        Assert.DoesNotContain("private", warming.GetRawText());
        var diagnosis = await CallAsync(client, "diagnose_failures", filter);
        Assert.True(diagnosis.GetProperty("truncated").GetBoolean());
        var groups = diagnosis.GetProperty("groups").EnumerateArray().ToArray();
        Assert.Equal(2, groups.Length);
        Assert.Equal(100, groups.Sum(group => group.GetProperty("count").GetInt32()));
        Assert.Contains(groups, group => group.GetProperty("error").GetString() == "timeout");
        Assert.Contains(groups, group => group.GetProperty("error").GetString() == "http");
        Assert.DoesNotContain("private", diagnosis.GetRawText());
        var summary = await CallAsync(client, "weekly_summary", new
        {
            filter.portal,
            from = DateTimeOffset.UtcNow.AddDays(-9),
            to = DateTimeOffset.UtcNow
        });
        Assert.True(summary.GetProperty("partial").GetBoolean());
        var totals = summary.GetProperty("totals");
        Assert.Equal(102, totals.GetProperty("failed").GetInt32());
        Assert.Equal(1, totals.GetProperty("success").GetInt32());
        var timeline = await CallAsync(client, "incident_timeline", filter);
        Assert.Equal(0, timeline.GetProperty("total").GetInt64());
        Assert.Empty(timeline.GetProperty("items").EnumerateArray());
        var incidents = await CallAsync(client, "incident_summary", filter);
        Assert.Equal(1, incidents.GetProperty("affectedJobs").GetInt32());
        Assert.Equal(102, incidents.GetProperty("failures").GetInt32());
        Assert.Equal(1, incidents.GetProperty("recoveries").GetInt32());
        var portals = await client.GetFromJsonAsync<JsonElement>("/api/portals?window=7d");
        Assert.Equal(2, portals.GetArrayLength());
        var changes = await CallAsync(client, "changes", new { before = 1 });
        Assert.Empty(changes.GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task CommandsRequireTheRightGrantRevisionAndApprovalAsync()
    {
        await using var target = await Fixture.StartAsync(_ => Task.CompletedTask);
        using var host = new Portal();
        using var manager = ControlTests.Agent(host);
        using var reader = host.Browser();
        reader.DefaultRequestHeaders.Authorization = new("Bearer", host.Reader);
        var draft = new
        {
            name = "Probe",
            description = "Readiness check",
            portal = "Shop",
            url = target.Url + "/test?probe=private",
            method = "GET",
            intervalSeconds = 600,
            timeoutSeconds = 5,
            enabled = false
        };
        var created = await CallAsync(manager, "command", new { action = "create", draft });
        var id = created.GetProperty("id").GetGuid();
        var list = await CallAsync(reader, "jobs", new { portal = "Shop" });
        _ = Assert.Single(list.GetProperty("jobs").EnumerateArray());
        Assert.DoesNotContain("private", list.GetRawText());
        var edit = await CallAsync(manager, "jobs", new { jobId = id });
        Assert.Equal(draft.url, edit.GetProperty("url").GetString());
        var hidden = await CallAsync(reader, "jobs", new { jobId = id });
        Assert.Equal("forbidden", hidden.GetProperty("code").GetString());
        var unknown = await CallAsync(manager, "jobs", new { jobId = Guid.NewGuid() });
        Assert.Equal("missing", unknown.GetProperty("code").GetString());
        var invalid = await CallAsync(manager, "command", new { action = "edit", id });
        Assert.Equal("invalid_field", invalid.GetProperty("code").GetString());
        var stale = await CallAsync(manager, "command", new { action = "resume", id, revision = 2 });
        Assert.Equal("stale", stale.GetProperty("code").GetString());
        var remove = new { action = "remove", id, revision = 1 };
        var denied = await CallAsync(reader, "command", remove);
        Assert.Equal("forbidden", denied.GetProperty("code").GetString());
        var challenge = await CallAsync(manager, "command", remove);
        Assert.Equal("confirmation_required", challenge.GetProperty("code").GetString());
        var token = challenge.GetProperty("confirmation").GetProperty("token").GetString();
        var receipt = await CallAsync(manager, "command", new { remove.action, id, revision = 1, confirmation = token });
        Assert.True(receipt.GetProperty("accepted").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await manager.GetAsync($"/api/jobs/{id}")).StatusCode);
    }

    [Fact]
    public async Task ManualRunReplaysItsReceiptAndRejectsReadOnlyClientsAsync()
    {
        await using var target = await Fixture.StartAsync(_ => Task.CompletedTask);
        using var host = new Portal();
        using var manager = ControlTests.Agent(host);
        var created = await manager.PostAsJsonAsync("/api/jobs", new
        {
            name = "Orders",
            description = "Refresh products",
            url = target.Url,
            method = "GET",
            intervalSeconds = 600,
            timeoutSeconds = 5,
            enabled = false
        });
        _ = created.EnsureSuccessStatusCode();
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var request = new { action = "run", id, revision = 1, key = Guid.NewGuid().ToString() };
        var receipt = await CallAsync(manager, "command", request);
        var repeated = await CallAsync(manager, "command", request);
        Assert.Equal(receipt.GetProperty("runId").GetGuid(), repeated.GetProperty("runId").GetGuid());
        manager.DefaultRequestHeaders.Authorization = new("Bearer", host.Reader);
        var denied = await CallAsync(manager, "command", request);
        Assert.Equal("forbidden", denied.GetProperty("code").GetString());
    }

    [Fact]
    public async Task MaintenanceCommandsShareTheRestCalendarAndEnforceAgentGrantsAsync()
    {
        using var host = new Portal();
        using var manager = ControlTests.Agent(host);
        using var reader = host.Browser();
        reader.DefaultRequestHeaders.Authorization = new("Bearer", host.Reader);
        const string path = "/api/settings/maintenance";
        const string command = "maintenance_command";
        var job = new
        {
            name = "Probe",
            description = "Private",
            url = "http://127.0.0.1/health",
            method = "GET",
            portal = "Shop",
            intervalSeconds = 600,
            timeoutSeconds = 5,
            enabled = false
        };
        var badKey = await CallAsync(manager, "command", new { action = "create", draft = job, key = "extra" });
        Assert.Equal("invalid_field", badKey.GetProperty("code").GetString());
        manager.DefaultRequestHeaders.Add("Idempotency-Key", "extra");
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync("/api/jobs", job)).StatusCode);
        _ = manager.DefaultRequestHeaders.Remove("Idempotency-Key");
        _ = (await manager.PostAsJsonAsync("/api/jobs", job)).EnsureSuccessStatusCode();
        var draft = new { job.portal, localTime = "23:55", zone = "UTC", frequency = "daily", durationMinutes = 10, enabled = true };
        var save = new { action = "save", draft };
        var absent = draft with { portal = "Absent" };
        var missing = await CallAsync(manager, command, new { action = "preview", draft = absent });
        Assert.Equal("missing", missing.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.NotFound,
            (await manager.PostAsJsonAsync(path + "/preview", absent)).StatusCode);
        var denied = await CallAsync(reader, command, save);
        Assert.Equal("forbidden", denied.GetProperty("code").GetString());
        var invalid = await CallAsync(manager, command, new { action = "skip", draft });
        Assert.Equal("invalid_field", invalid.GetProperty("code").GetString());
        var preview = await CallAsync(manager, command, save with { action = "preview" });
        Assert.Equal(5, preview.GetProperty("upcoming").GetArrayLength());
        var empty = await CallAsync(reader, "maintenance", new { job.portal });
        Assert.Empty(empty.GetProperty("series").EnumerateArray());
        Assert.True((await CallAsync(manager, command, save)).GetProperty("accepted").GetBoolean());
        var stale = await CallAsync(manager, command, save with { action = "preview" });
        Assert.Equal("stale", stale.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.PreconditionFailed,
            (await manager.PostAsJsonAsync(path + "/preview", draft)).StatusCode);
        var duplicate = await CallAsync(manager, command, save);
        Assert.Equal("stale", duplicate.GetProperty("code").GetString());
        var current = await reader.GetFromJsonAsync<JsonElement>(path + "?portal=Shop");
        var series = Assert.Single(current.GetProperty("series").EnumerateArray());
        var start = series.GetProperty("upcoming")[0].GetProperty("starts").GetDateTimeOffset();
        var skip = new { job.portal, start, revision = 1 };
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsJsonAsync(path + "/skip", skip)).StatusCode);
        var accepted = await CallAsync(manager, command, new { action = "skip", skip });
        Assert.True(accepted.GetProperty("accepted").GetBoolean());
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await manager.PostAsJsonAsync(path + "/skip", skip)).StatusCode);
        var loaded = await CallAsync(reader, "maintenance", new { job.portal });
        var updated = Assert.Single(loaded.GetProperty("series").EnumerateArray());
        Assert.Equal(start, updated.GetProperty("skipped").GetDateTimeOffset());
        Assert.Equal(2, updated.GetProperty("revision").GetInt64());
        var hidden = new
        {
            job.portal,
            draft.localTime,
            draft.zone,
            draft.frequency,
            draft.durationMinutes,
            draft.enabled,
            revision = 2,
            announce = true
        };
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PutAsJsonAsync(path + "/series", hidden)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await manager.PostAsJsonAsync(path + "/preview", hidden)).StatusCode);
        _ = (await manager.PostAsJsonAsync(path + "/preview", hidden with { announce = false }))
            .EnsureSuccessStatusCode();
        _ = (await manager.PutAsJsonAsync(path + "/series", hidden with { announce = false })).EnsureSuccessStatusCode();
    }

    private static Definition Seed(Portal host)
    {
        var job = new Definition(new(Guid.NewGuid()), new(1),
            new(new("Probe"), new("Test"), new("https://example.test/?q=private"), new(600), new(10),
                false, new("GET", null, null), new("Shop")));
        var end = DateTimeOffset.UtcNow.AddMinutes(-1);
        Run Sample(int seconds, int? code, string? error)
        {
            return Run.Create(job, new(Guid.NewGuid()), null, end.AddSeconds(-seconds).AddMilliseconds(-25))
                .Complete(end.AddSeconds(-seconds), new(code, error, 25));
        }

        var errors = Enumerable.Range(1, 101).Select(i => Sample(i, 503, RunError.HTTP));
        host.Services.GetRequiredService<ITestArchive>().Retained =
        [
            .. errors, Sample(0, null, RunError.TIMEOUT), Sample(102, 200, null) with { Recovery = true },
            Sample(0, 503, RunError.HTTP) with { Portal = new("Other") }
        ];
        return job;
    }

    private static async Task<JsonElement> CallAsync(HttpClient client, string name, object arguments)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp");
        request.Headers.Add("Accept", "application/json, text/event-stream");
        request.Content = JsonContent.Create(new
        {
            jsonrpc = "2.0",
            id = 1,
            method = "tools/call",
            @params = new { name, arguments }
        });
        using var response = await client.SendAsync(request);
        _ = response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync();
        var data = body.Split('\n').FirstOrDefault(line => line.StartsWith("data:", StringComparison.Ordinal));
        var envelope = JsonSerializer.Deserialize<JsonElement>(data?["data:".Length..] ?? body);
        var result = envelope.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString();
        return JsonSerializer.Deserialize<JsonElement>(result!);
    }
}
