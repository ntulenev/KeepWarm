using System.Collections.Immutable;

namespace KeepWarm.Models;

/// <summary>
/// Bounded recent activity for the visible jobs.
/// </summary>
/// <param name="Marks">
/// Recent redacted events.
/// </param>
public sealed record JobActivity(ImmutableArray<Run> Marks)
{
    /// <summary>
    /// Current schedule evidence independent of the marks shown in a report.
    /// </summary>
    public ImmutableDictionary<JobId, ScheduleEvidence> Schedules { get; init; } = [];

    /// <summary>
    /// Recent comparable evidence independent of the selected chart period.
    /// </summary>
    public ImmutableDictionary<JobId, RiskEvidence> Risks { get; init; } = [];

    /// <summary>
    /// Maximum number of recent marks displayed per job.
    /// </summary>
    public const int LIMIT = 20;
}
