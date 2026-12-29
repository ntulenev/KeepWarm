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
        app.MapGet("/api/dashboard", (ISchedules service) =>
            Results.Ok(View.Dashboard(service.Read())));
        app.MapGet("/api/runs/{id:guid}", (Guid id, ISchedules service) =>
        {
            var snapshot = service.Read();
            var run = snapshot.Runs.FirstOrDefault(r => r.Id.Value == id)
                ?? snapshot.Jobs.Select(j => j.Active)
                    .FirstOrDefault(r => r?.Id.Value == id);
            return Results.Ok(View.Event(run ?? throw new RejectedException("missing")));
        });
        app.MapPost("/api/jobs", (Draft draft, HttpContext http, ISchedules service) =>
            ApplyAsync(http, service, "create", null, draft));
        app.MapPost("/api/jobs/{id:guid}/resume",
            (Guid id, HttpContext http, ISchedules service) =>
                ApplyAsync(http, service, "resume", id, null));
    }

    private static async Task<IResult> ApplyAsync(HttpContext http, ISchedules service,
        string action, Guid? id, Draft? draft)
    {
        Revision? expected = long.TryParse(http.Request.Headers.IfMatch.ToString()
            .Trim('"'), out var version) ? new(version) : null;
        var receipt = await service.ExecuteAsync(new(action,
            id is null ? null : new(id.Value), expected, draft?.Parse()),
            http.RequestAborted);
        var job = receipt.Definition!;
        http.Response.Headers.ETag = $"\"{job.Revision.Value}\"";
        var value = View.Job(service.Read().Jobs.First(j => j.Job.Id == job.Id));
        return id == null ? Results.Created($"/api/jobs/{job.Id.Value}", value)
            : Results.Ok(value);
    }
}
