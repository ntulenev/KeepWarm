using KeepWarm.Models;

namespace KeepWarm.Transport;

/// <summary>
/// Describes the completeness of a reporting window.
/// </summary>
/// <param name="Start">
/// First available instant.
/// </param>
/// <param name="Limited">
/// Whether retention shortened the window.
/// </param>
/// <param name="Pending">
/// Number of queued events.
/// </param>
/// <param name="Missing">
/// Whether events are missing.
/// </param>
/// <param name="Delayed">
/// Whether ingestion is delayed.
/// </param>
/// <param name="Partial">
/// Whether any limitation applies.
/// </param>
public sealed record CoverageResponse(
    DateTimeOffset Start,
    bool Limited,
    int Pending,
    bool Missing,
    bool Delayed,
    bool Partial)
{
    /// <summary>
    /// Scheduler observations for the tracked portion of the window.
    /// </summary>
    public MonitoringResponse? Monitoring { get; private init; }

    /// <summary>
    /// Selects the fields shared by HTTP and MCP clients.
    /// </summary>
    /// <param name="value">
    /// Domain result.
    /// </param>
    public static CoverageResponse From(ReportCoverage value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(value.Start, value.Limited, value.Pending, value.Missing, value.Delayed, value.Partial)
        {
            Monitoring = value.Monitoring is { } report
                ? new(report.From, report.To, report.Percentage,
                    [.. report.Gaps.Select(Interruption)])
                : null
        };
    }

    private static InterruptionResponse Interruption(MonitoringGap gap) =>
        new(gap.From, gap.To, gap.Estimated, gap.Cause.Value,
            gap.Schedules is { } ranges ?
            [.. ranges.GroupBy(r => r.Job).Select(group =>
            {
                var job = group.First();
                return new GapJobResponse(job.Job.Value, job.Name.Value,
                    job.Portal.Value, job.First, group.Sum(r => r.Count));
            })] : null);
}
