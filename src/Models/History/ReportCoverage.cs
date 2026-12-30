namespace KeepWarm.Models;

/// <summary>
/// Explains the bounds and completeness of a retained report.
/// </summary>
/// <param name="Start">
/// First supported timestamp.
/// </param>
/// <param name="Limited">
/// The range predates available history.
/// </param>
/// <param name="Pending">
/// Events still awaiting persistence.
/// </param>
/// <param name="Missing">
/// Failed or dropped writes.
/// </param>
/// <param name="Delayed">
/// Writer lag exceeds the healthy limit.
/// </param>
public sealed record ReportCoverage(DateTimeOffset Start, bool Limited, int Pending, bool Missing, bool Delayed)
{
    /// <summary>
    /// Whether results may still change or exclude part of the range.
    /// </summary>
    public bool Partial => Limited || Pending > 0 || Missing || Delayed || Interrupted;

    /// <summary>
    /// Whether scheduler evidence is missing within the selected range.
    /// </summary>
    public bool Interrupted => Monitoring is { Gaps.IsEmpty: false };

    /// <summary>
    /// Scheduler coverage, separate from the outcomes of recorded requests.
    /// </summary>
    public MonitoringCoverage? Monitoring { get; init; }
}
