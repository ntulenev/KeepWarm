using KeepWarm.Abstractions.Application;
using KeepWarm.Models;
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
        _ = app.MapGet("/api/settings/dashboard", (IPortalSettings settings) =>
            Results.Ok(new { published = settings.Publication.Enabled }));
        _ = app.MapPut("/api/settings/dashboard", async (HttpContext http, PublicationChange change,
            IPortalSettings settings, CancellationToken token) =>
        {
            var published = change.Published ??
                throw new InvalidFieldException("published", "Choose whether to publish the dashboard.");
            await settings.PublishAsync(published, new(http.User.FindFirst("actor")!.Value), token);
            return Results.Ok(new { published = settings.Publication.Enabled });
        });

        _ = app.MapGet("/public", (IPortalSettings settings) =>
            settings.Publication.Enabled ? Results.Content(PAGE, "text/html") : Results.NotFound());
        _ = app.MapGet("/public/data", async (IPublicDashboard dashboard, CancellationToken token) =>
        {
            var report = await dashboard.ReadAsync(token);
            return report == null ? Results.NotFound() : Results.Ok(new
            {
                report.AsOf,
                jobs = report.Jobs.Select(job => new
                {
                    name = job.Name.Value,
                    portal = job.Portal.Value,
                    status = job.Status.Value,
                    uptime = job.Uptime.Percentage,
                    chart = job.Chart.Select(sample => sample.Percentage)
                })
            });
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
