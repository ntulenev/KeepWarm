using KeepWarm.Abstractions.Application;
using KeepWarm.Models;
using KeepWarm.Transport;

namespace KeepWarm.Routing;

/// <summary>
/// Projects application reports for both REST and MCP adapters.
/// </summary>
internal static class ReportResponses
{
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
    internal static async Task<object> SummaryAsync(Snapshot snapshot, IHistoryReader history,
        RunQuery query, string? window, CancellationToken token, bool warmingOnly = false,
        bool comparable = false)
    {
        var filter = query.Filter(snapshot.Now, window);
        var result = await history.ReportAsync(snapshot, filter, comparable, token);
        var report = result.Data;
        return warmingOnly
            ? View.Warming(snapshot, result.Filter, report.Activity, result.Status, report.Summary.Schedule)
            : View.Dashboard(snapshot, result.Filter, report, result.Status);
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
    internal static async Task<object> TimelineAsync(Snapshot snapshot, IHistoryReader history,
        RunQuery query, string? window, CancellationToken token)
    {
        var filter = query.Filter(snapshot.Now, window ?? "7d");
        var report = await history.TimelineAsync(filter, token);
        var completeness = history.Status.Coverage(snapshot.Now, filter.Period.From, filter.Period.To);
        return new
        {
            filter.Period.From,
            filter.Period.To,
            completeness = CoverageResponse.From(completeness),
            completeness.Partial,
            active = report.Active.Select(item => new
            {
                jobId = item.Job.Value,
                name = item.Name.Value,
                portal = item.Portal.Value,
                item.Opened,
                opening = item.Opening?.Value,
                item.Failed,
                failure = item.Failure?.Value,
                delivery = item.Delivery?.Value,
                durationMinutes = item.Opened is { } start
                    ? (long?)Math.Max(0, (snapshot.Now - start).TotalMinutes) : null
            }),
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
}
