using KeepWarm.Abstractions.Application;
using KeepWarm.Models;
using KeepWarm.Transport;


namespace KeepWarm.Routing;

/// <summary>
/// Routes versioned schedule commands and snapshot reads.
/// </summary>
internal static class Jobs
{
    /// <summary>
    /// Installs operator and agent endpoints.
    /// </summary>
    /// <param name="app">
    /// Configured application.
    /// </param>
    internal static void Map(WebApplication app)
    {
        _ = app.MapGet("/api/configuration", (ISchedules service) =>
            Results.Ok(new { format = 1, jobs = service.Read().Jobs.Select(View.Edit) }));
        _ = app.MapPost("/api/configuration", async (ScheduleBundle file, HttpContext http,
            ISchedules service, CancellationToken token) =>
        {
            var jobs = file.Validate().Select(draft =>
                Commands.Create(http, "create", null, null, draft, null, null, null).Draft!).ToArray();
            await service.ImportAsync(jobs, new(http.User.FindFirst("actor")!.Value), token);
            return Results.Ok(new { imported = jobs.Length });
        });
        _ = app.MapGet("/api/changes", async (long? before, ISchedules service,
            CancellationToken token) => Results.Ok(View.Changes(await service.ChangesAsync(before is { } cursor ? new(cursor) : null, token))));
        _ = app.MapGet("/api/dashboard", async (ISchedules service, IHistory history,
            [AsParameters] RunQuery query, string? window, bool? comparable, CancellationToken token) =>
            Results.Ok(await SummaryAsync(service.Read(), history, query, window, token,
                comparable: comparable == true)));
        _ = app.MapGet("/api/incidents", async (ISchedules service, IHistory history,
            Guid? jobId, string? portal, DateTimeOffset? from, DateTimeOffset? to,
            string? window, CancellationToken token) =>
            Results.Ok(await TimelineAsync(service.Read(), history,
                new(jobId, from, to, null, null, null, null, portal), window, token)));
        _ = app.MapGet("/api/warming", async (ISchedules service, IHistory history,
            Guid? jobId, string? portal, DateTimeOffset? from, DateTimeOffset? to,
            string? window, CancellationToken token) =>
            Results.Ok(await SummaryAsync(service.Read(), history,
                new(jobId, from, to, null, null, null, null, portal), window, token, warmingOnly: true)));
        _ = app.MapGet("/api/catalogue", async (ISchedules service, IHistory history,
            [AsParameters] RunQuery query, string? window, CancellationToken token) =>
        {
            var snapshot = service.Read();
            var filter = query.Filter(snapshot.Now, window);
            var ids = filter.VisibleJobs(snapshot).Select(j => j.Job.Id).ToArray();
            var activity = await history.ActivityAsync(filter, ids, token);
            return Results.Ok(View.Catalogue(snapshot, filter, activity, history.Status));
        });
        _ = app.MapGet("/api/portals", async (ISchedules service, IHistory history,
            [AsParameters] RunQuery query, string? window, CancellationToken token) =>
        {
            var filter = query.Filter(service.Read().Now, window);
            var results = await history.PortalsAsync(filter, token);
            return Results.Ok(results.Select(p => new
            {
                portal = p.Key.Value,
                p.Value.Success,
                p.Value.Failed,
                p.Value.Skipped,
                p.Value.Rate,
                p.Value.Average,
                p.Value.P95
            }));
        });
        _ = app.MapGet("/api/runs.csv", (ISchedules service, IHistory history,
            [AsParameters] RunQuery query, string? window, CancellationToken token) =>
        {
            var now = service.Read().Now;
            _ = query.Filter(now, window);
            return Results.Stream(async stream =>
            {
                await using var writer = new StreamWriter(stream, leaveOpen: true);
                await writer.WriteLineAsync(Csv.Row(null).AsMemory(), token);
                var next = query;
                while (true)
                {
                    var rows = await history.PageAsync(next.Filter(now, window), token);
                    foreach (var run in rows.Take(HistoryFilter.LIMIT))
                    {
                        await writer.WriteLineAsync(Csv.Row(run).AsMemory(), token);
                    }

                    if (rows.Length <= HistoryFilter.LIMIT)
                    {
                        break;
                    }

                    var last = rows[HistoryFilter.LIMIT - 1];
                    next = query with { Cursor = $"{last.Time.UtcTicks}.{last.Id.Value}" };
                }
            }, "text/csv; charset=utf-8", "keepwarm-history.csv");
        });
        _ = app.MapGet("/api/runs", async (ISchedules service, IHistory history,
            [AsParameters] RunQuery query, string? window, bool? includeSummary, CancellationToken token) =>
        {
            var snapshot = service.Read();
            var filter = query.Filter(snapshot.Now, window);
            if (includeSummary == true)
            {
                var page = await history.BrowseAsync(filter, token);
                return Results.Ok(RunQuery.Page(snapshot, filter, page.Rows,
                    View.History(snapshot, filter, page, history.Status)));
            }

            return Results.Ok(RunQuery.Page(snapshot, filter, await history.PageAsync(filter, token)));
        });
        _ = app.MapGet("/api/runs/{id:guid}", async (Guid id, ISchedules service,
            IHistory history, CancellationToken token) =>
        {
            var snapshot = service.Read();
            var filter = new RunQuery(null, null, null, null, null, null, null)
                .Filter(snapshot.Now, runId: id);
            var run = snapshot.Jobs.Select(j => j.Active).FirstOrDefault(r => r?.Id.Value == id)
                ?? snapshot.Runs.FirstOrDefault(r => r.Id.Value == id &&
                    r.Time >= history.Status.Policy.Cutoff(snapshot.Now))
                ?? (await history.PageAsync(filter, token)).FirstOrDefault()
                ?? throw new RejectedException("missing");
            return Results.Ok(View.Event(run, !snapshot.Jobs.Any(j => j.Job.Id == run.JobId)));
        });
        _ = app.MapGet("/api/settings/alerts", async (IPortalSettings settings, IChannelDiagnostics delivery,
            CancellationToken token) =>
        {
            var rule = await settings.AlertsAsync(token);
            return Results.Ok(new
            {
                settings.Configured,
                channels = delivery.Channels.Select(c => c.Value),
                rule.Enabled,
                threshold = rule.Threshold.Value,
                rule.Pending,
                rule.Failed,
                rule.Daily,
                rule.Weekly,
                rule.Missed
            });
        });
        _ = app.MapPost("/api/settings/notifications/test", async (ChannelTest input, IChannelDiagnostics delivery,
            CancellationToken token) =>
        {
            if (!input.Confirmed)
            {
                throw new InvalidFieldException("confirmed", "Confirm the test notification.");
            }

            var outcome = await delivery.TestAsync(new(input.Channel), token);
            return Results.Ok(new { input.Channel, outcome = outcome.Value });
        });
        _ = app.MapPut("/api/settings/alerts", async (HttpContext http, AlertChange rule, IPortalSettings settings,
            CancellationToken token) =>
        {
            var preferences = new AlertPreferences(rule.Enabled, new(rule.Threshold),
                rule.Daily, rule.Weekly, rule.Missed);
            await settings.AlertsAsync(preferences, new(http.User.FindFirst("actor")!.Value), token);
            return Results.NoContent();
        });
        _ = app.MapPut("/api/settings/maintenance", async (HttpContext http, WindowChange change, IPortalSettings settings,
            CancellationToken token) =>
        {
            var plan = new MaintenancePlan(change.Starts, change.Ends, change.DurationMinutes);
            await settings.MaintainAsync(new(change.Portal), plan, new(http.User.FindFirst("actor")!.Value), token);
            return Results.NoContent();
        });
        _ = app.MapGet("/api/settings/history", async (int? days, IHistory history,
            CancellationToken token) =>
        {
            var expected = history.Status.Policy.Days.Value;
            var preview = await history.PreviewAsync(new(days ?? expected), token);
            return Results.Ok(new { expected, count = preview.Count, cutoff = preview.Cutoff });
        });
        _ = app.MapPut("/api/settings/history", async (HttpContext http, HistoryChange change, IHistory history,
            CancellationToken token) =>
        {
            _ = await history.SetAsync(new(change.Days), new(change.Expected), change.Confirmed,
                new(http.User.FindFirst("actor")!.Value), token);
            return Results.NoContent();
        });
        _ = app.MapPost("/api/jobs/preview", (PreviewRequest input, ISchedules service) =>
        {
            var ids = (input.Ids ?? []).Select(id => new JobId(id)).ToArray();
            var preview = service.Preview(ids, input.Draft?.Parse());
            return Results.Ok(new
            {
                preview.Workers,
                preview.Free,
                preview.StaggerSeconds,
                preview.Peak,
                preview.Missed,
                preview.Starts
            });
        });
        _ = app.MapGet("/api/jobs", (ISchedules service, string? search, string? method,
            bool? enabled, string? outcome, string? portal) =>
        {
            var group = PortalName.Filter(portal);
            return Results.Ok(service.Read().Jobs.Where(j =>
                (group == null || j.Job.Spec.Portal == group) &&
                (method == null || j.Job.Spec.Payload.Method.Value == method) &&
                (enabled == null || j.Job.Spec.Enabled == enabled) &&
                (outcome == null || (j.Latest?.Outcome.Value ?? "never") == outcome) &&
                (search == null || string.Join(' ', j.Job.Spec.Name.Value,
                    j.Job.Spec.Description.Value, j.Job.Spec.Target.Safe)
                    .Contains(search, StringComparison.OrdinalIgnoreCase)))
                .Select(View.Job));
        });
        _ = app.MapGet("/api/jobs/{id:guid}", (Guid id, HttpContext http, ISchedules service) =>
        {
            var job = service.Read().Jobs.FirstOrDefault(j => j.Job.Id.Value == id)
                ?? throw new RejectedException("missing");
            http.Response.Headers.ETag = $"\"{job.Job.Revision.Value}\"";
            return Results.Ok(View.Edit(job));
        });
        _ = app.MapPut("/api/jobs/{id:guid}",
            (Guid id, Draft draft, HttpContext http, ISchedules service) =>
                ApplyAsync(http, service, "edit", id, draft));
        _ = app.MapDelete("/api/jobs/{id:guid}", (Guid id, HttpContext http, ISchedules service) =>
            ApplyAsync(http, service, "remove", id, null));
        _ = app.MapPost("/api/jobs/{id:guid}/pause", (Guid id, HttpContext http, ISchedules service) =>
            ApplyAsync(http, service, "pause", id, null));
        _ = app.MapPost("/api/jobs/{id:guid}/run", (Guid id, HttpContext http, ISchedules service) =>
            ApplyAsync(http, service, "run", id, null));
        _ = app.MapPost("/api/jobs", (Draft draft, HttpContext http, ISchedules service) =>
            ApplyAsync(http, service, "create", null, draft));
        _ = app.MapPost("/api/jobs/{id:guid}/resume",
            (Guid id, HttpContext http, ISchedules service) =>
                ApplyAsync(http, service, "resume", id, null));
    }

    /// <summary>
    /// Reads a consistent dashboard for both transports.
    /// </summary>
    /// <param name="snapshot">
    /// Current jobs.
    /// </param>
    /// <param name="history">
    /// Retained observations.
    /// </param>
    /// <param name="query">
    /// Requested filters.
    /// </param>
    /// <param name="window">
    /// Optional preset.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    /// <param name="warmingOnly">
    /// Return only scheduled health and counts for readers and agents.
    /// </param>
    /// <param name="comparable">
    /// Limit a job detail report to revisions with identical health criteria.
    /// </param>
    /// <returns>
    /// Aggregates and recent results.
    /// </returns>
    internal static async Task<object> SummaryAsync(Snapshot snapshot, IHistory history,
        RunQuery query, string? window, CancellationToken token, bool warmingOnly = false,
        bool comparable = false)
    {
        var filter = query.Filter(snapshot.Now, window);
        var ids = filter.VisibleJobs(snapshot).Select(j => j.Job.Id).ToArray();
        if (comparable)
        {
            if (filter.Job == null || ids.Length != 1)
            {
                throw new InvalidFieldException("jobId", "Choose a current job.");
            }

            filter = filter with { MinRevision = filter.VisibleJobs(snapshot).Single().Job.HealthSince };
        }

        var report = await history.ReportAsync(filter, ids, token);
        return warmingOnly
            ? View.Warming(snapshot, filter, report.Activity, history.Status, report.Summary.Schedule)
            : View.Dashboard(snapshot, filter, report, history.Status);
    }

    /// <summary>
    /// Shares the same bounded, redacted timeline between REST and MCP.
    /// </summary>
    /// <param name="snapshot">
    /// Current schedules.
    /// </param>
    /// <param name="history">
    /// Retained event queries.
    /// </param>
    /// <param name="query">
    /// Optional range, job and portal.
    /// </param>
    /// <param name="window">
    /// Optional time preset, defaulting to seven days.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    internal static async Task<object> TimelineAsync(Snapshot snapshot, IHistory history,
        RunQuery query, string? window, CancellationToken token)
    {
        var filter = query.Filter(snapshot.Now, window ?? "7d");
        var report = await history.TimelineAsync(filter, token);
        var completeness = history.Status.Coverage(snapshot.Now, filter.Period.From);
        return new
        {
            filter.Period.From,
            filter.Period.To,
            completeness = CoverageResponse.From(completeness),
            completeness.Partial,
            report.Opened,
            report.Recovered,
            report.Total,
            truncated = report.Total > report.Items.Length,
            items = report.Items.Select(item => new
            {
                key = item.Key.Value,
                item.Time,
                kind = item.Kind.Value,
                jobId = item.JobId?.Value,
                name = item.Name?.Value,
                portal = item.Portal?.Value,
                state = item.State.Value,
                opening = item.Opening?.Value,
                failure = item.Failure?.Value,
                recovery = item.Recovery?.Value,
                channels = item.Channels.Select(ChannelResponse.From)
            })
        };
    }

    private static async Task<IResult> ApplyAsync(HttpContext http, ISchedules service,
        string action, Guid? id, Draft? draft)
    {
        Revision? expected = long.TryParse(http.Request.Headers.IfMatch.ToString()
            .Trim('"'), out var version) ? new(version) : null;
        var headers = http.Request.Headers;
        var receipt = await service.ExecuteAsync(Commands.Create(http, action, id,
            expected?.Value, draft, headers["Idempotency-Key"].FirstOrDefault(),
            headers["X-Confirmation"].FirstOrDefault(),
            Uri.UnescapeDataString(headers["X-Job-Name"].ToString())), http.RequestAborted);
        if (receipt.Run is { } run)
        {
            var url = $"/api/runs/{run.Value}";
            return Results.Accepted(url, new { id = run.Value, url });
        }
        if (receipt.View is not { } current)
        {
            return Results.NoContent();
        }

        var job = current.Job;
        http.Response.Headers.ETag = $"\"{job.Revision.Value}\"";
        var value = View.Job(current);
        return id == null ? Results.Created($"/api/jobs/{job.Id.Value}", value)
            : Results.Ok(value);
    }
}
