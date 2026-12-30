using KeepWarm.Abstractions.Application;
using KeepWarm.Transport;

namespace KeepWarm.Routing;

/// <summary>
/// Separates anonymous status reads from authenticated policy changes.
/// </summary>
internal static class DashboardRoutes
{
    /// <summary>
    /// Registers the public page and administrator publication control.
    /// </summary>
    /// <param name="app">
    /// Configured host.
    /// </param>
    internal static void Map(WebApplication app)
    {
        _ = app.MapGet("/api/settings/risks", async (IPortalSettings settings, CancellationToken token) =>
            Results.Ok(RiskChange.From(await settings.RisksAsync(token))));
        _ = app.MapPut("/api/settings/risks", async (HttpContext http, RiskChange change,
            IPortalSettings settings, CancellationToken token) =>
        {
            var policy = change.Parse();
            await settings.SaveRisksAsync(policy, new(http.User.FindFirst("actor")!.Value), token);
            return Results.Ok(RiskChange.From(policy));
        });
        _ = app.MapGet("/api/settings/dashboard", (IPortalSettings settings, ISchedules schedules) =>
            Results.Ok(PublicationChange.Options(settings.Publication, schedules.Read())));
        _ = app.MapPost("/api/settings/dashboard/preview", async (IPortalSettings settings, ISchedules schedules,
            IPublicDashboard dashboard, PublicationChange change, CancellationToken token) =>
        {
            var draft = change.Parse(settings.Publication, schedules.Read());
            return Results.Ok(PublicationChange.Visitor(await dashboard.PreviewAsync(draft, token)));
        });
        _ = app.MapPut("/api/settings/dashboard", async (HttpContext http, PublicationChange change,
            IPortalSettings settings, ISchedules schedules, CancellationToken token) =>
        {
            var draft = change.Parse(settings.Publication, schedules.Read());
            await settings.PublishAsync(draft, new(http.User.FindFirst("actor")!.Value), token);
            return Results.Ok(PublicationChange.Options(settings.Publication, schedules.Read()));
        });

        _ = app.MapGet("/public", (IPortalSettings settings, ISchedules schedules) =>
            settings.Publication.VisibleIn(schedules.Read()) ? Results.Content(PAGE, "text/html") : Results.NotFound());
        _ = app.MapGet("/public/data", async (IPublicDashboard dashboard, CancellationToken token) =>
        {
            var report = await dashboard.ReadAsync(token);
            return report == null ? Results.NotFound() : Results.Ok(PublicationChange.Visitor(report));
        });
    }

    private const string PAGE = """
        <!doctype html>
        <html lang="en">
        <head>
          <meta charset="utf-8">
          <meta name="viewport" content="width=device-width, initial-scale=1">
          <meta name="robots" content="noindex,nofollow">
          <title>Service status · KeepWarm</title>
          <link rel="icon" href="/favicon.svg">
          <link rel="stylesheet" href="/site.css">
          <link rel="stylesheet" href="/public.css">
          <script type="module" src="/assets/main.js"></script>
        </head>
        <body>
          <main id="public-dashboard">
            <div class="masthead">
              <div class="brand"><img src="/coil.svg" alt="" width="40" height="40">KeepWarm</div>
              <span id="updated" role="status">Loading status…</span>
            </div>
            <div id="report"></div>
          </main>
        </body>
        </html>
        """;
}
