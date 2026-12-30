using KeepWarm.Abstractions.Application;
using KeepWarm.Models;
using KeepWarm.Transport;

namespace KeepWarm.Routing;

/// <summary>
/// Maps authenticated calendar reads, previews and maintenance commands.
/// </summary>
internal static class MaintenanceRoutes
{
    /// <summary>
    /// Registers the portal maintenance endpoints.
    /// </summary>
    /// <param name="app">
    /// Configured host.
    /// </param>
    internal static void Map(WebApplication app)
    {
        _ = app.MapGet("/api/settings/maintenance", (ISchedules service, string? portal) =>
            Results.Ok(MaintenanceView.Overview(service.Read(), PortalName.Filter(portal))));
        _ = app.MapPut("/api/settings/maintenance", async (HttpContext http, WindowChange change, IPortalSettings settings,
            CancellationToken token) =>
        {
            var plan = new MaintenancePlan(change.Starts, change.Ends, change.DurationMinutes, change.Announce);
            await settings.MaintainAsync(new(change.Portal), plan, new(http.User.FindFirst("actor")!.Value), token);
            return Results.NoContent();
        });
        _ = app.MapPost("/api/settings/maintenance/preview", (HttpContext http, SeriesChange draft,
            ISchedules service) =>
        {
            if (draft.Announce && !http.User.IsInRole("admin"))
            {
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            }
            return Results.Ok(MaintenanceView.Preview(draft.Parse(), service.Read()));
        });
        _ = app.MapPut("/api/settings/maintenance/series", async (HttpContext http, SeriesChange draft,
            IPortalSettings settings, CancellationToken token) =>
        {
            if (draft.Announce && !http.User.IsInRole("admin"))
            {
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            }

            await settings.SaveSeriesAsync(draft.Parse(), new(http.User.FindFirst("actor")!.Value), token);
            return Results.NoContent();
        });
        _ = app.MapPost("/api/settings/maintenance/skip", async (HttpContext http, SeriesSkip skip,
            IPortalSettings settings, CancellationToken token) =>
        {
            await settings.SkipNextAsync(skip.Target(), new(skip.Revision), skip.Start,
                new(http.User.FindFirst("actor")!.Value), token);
            return Results.NoContent();
        });
    }
}
