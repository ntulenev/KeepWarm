using System.Collections.Immutable;

namespace KeepWarm.Models;

/// <summary>
/// Read-only report shared with anonymous visitors.
/// </summary>
/// <param name="AsOf">
/// End of the rolling day.
/// </param>
/// <param name="Jobs">
/// Public entries for current jobs.
/// </param>
/// <param name="IncompleteHours">
/// Hourly coverage warnings without internal diagnostics.
/// </param>
public sealed record PublishedDashboard(
    DateTimeOffset AsOf,
    ImmutableArray<PublishedJob> Jobs,
    ImmutableArray<bool> IncompleteHours)
{
    /// <summary>
    /// Number of one-hour intervals in the report.
    /// </summary>
    public const int HOURS = 24;
}
