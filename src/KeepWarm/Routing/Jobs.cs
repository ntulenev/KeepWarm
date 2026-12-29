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
        _ = app.MapGet("/api/dashboard", (ISchedules service, string? window, Guid? jobId) =>
            Results.Ok(View.Dashboard(service.Read(), window, jobId)));
        _ = app.MapGet("/api/runs", (ISchedules service, [AsParameters] RunQuery query) =>
            Results.Ok(query.Page(service.Read())));
        _ = app.MapGet("/api/runs/{id:guid}", (Guid id, ISchedules service) =>
        {
            var snapshot = service.Read();
            var run = snapshot.Runs.FirstOrDefault(r => r.Id.Value == id)
                ?? snapshot.Jobs.Select(j => j.Active)
                    .FirstOrDefault(r => r?.Id.Value == id);
            return Results.Ok(View.Event(run ?? throw new RejectedException("missing"),
                !snapshot.Jobs.Any(j => j.Job.Id == run.JobId)));
        });
        _ = app.MapGet("/api/jobs", (ISchedules service, string? search, string? method,
            bool? enabled, string? outcome) =>
            Results.Ok(service.Read().Jobs.Where(j =>
                (method == null || j.Job.Spec.Payload.Method == method) &&
                (enabled == null || j.Job.Spec.Enabled == enabled) &&
                (outcome == null || (j.Latest?.Outcome ?? "never") == outcome) &&
                (search == null || string.Join(' ', j.Job.Spec.Name.Value,
                    j.Job.Spec.Description.Value, j.Job.Spec.Target.Safe)
                    .Contains(search, StringComparison.OrdinalIgnoreCase)))
                .Select(View.Job)));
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
