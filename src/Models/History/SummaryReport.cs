namespace KeepWarm.Models;

/// <summary>
/// Dashboard data and the exact selection applied to it.
/// </summary>
/// <param name="Filter">
/// Original window and comparable job scope.
/// </param>
/// <param name="Data">
/// Measurements and recent activity.
/// </param>
/// <param name="Status">
/// Coverage at the end of the read.
/// </param>
public sealed record SummaryReport(HistoryFilter Filter, Report Data, HistoryStatus Status);
