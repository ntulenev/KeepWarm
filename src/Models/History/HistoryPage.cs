using System.Collections.Immutable;

namespace KeepWarm.Models;

/// <summary>
/// Filtered page with counts for the selected portal and range.
/// </summary>
/// <param name="Rows">
/// Matching events including one lookahead row.
/// </param>
/// <param name="Manual">
/// Manual attempts across the range.
/// </param>
/// <param name="Scheduled">
/// Scheduled attempts across the range.
/// </param>
/// <param name="Oldest">
/// Earliest retained event across all portals.
/// </param>
public sealed record HistoryPage(
    ImmutableArray<Run> Rows,
    int Manual,
    int Scheduled,
    DateTimeOffset? Oldest);
