using System.Collections.Immutable;

namespace KeepWarm.Models;

/// <summary>
/// Bounded result of an aggregate history query.
/// </summary>
/// <param name="Totals">
/// Window totals.
/// </param>
/// <param name="Manual">
/// Manual attempts.
/// </param>
/// <param name="Scheduled">
/// Scheduled attempts.
/// </param>
/// <param name="Oldest">
/// Earliest retained event.
/// </param>
/// <param name="Buckets">
/// Non-empty UTC buckets.
/// </param>
/// <param name="Marks">
/// Recent redacted rows for displayed jobs.
/// </param>
/// <param name="Streaks">
/// Consecutive failures within current retention.
/// </param>
public sealed record Report(
    Statistics Totals,
    int Manual,
    int Scheduled,
    DateTimeOffset? Oldest,
    ImmutableArray<Bucket> Buckets,
    ImmutableArray<Run> Marks,
    ImmutableDictionary<JobId, int>? Streaks = null);
