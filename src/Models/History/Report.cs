using System.Collections.Immutable;

namespace KeepWarm.Models;

/// <summary>
/// Dashboard measurements read from the same database snapshot.
/// </summary>
/// <param name="Summary">
/// Exact window totals and latencies.
/// </param>
/// <param name="Oldest">
/// Earliest retained event.
/// </param>
/// <param name="Buckets">
/// Non-empty UTC buckets.
/// </param>
/// <param name="Activity">
/// Marks and retained streaks of visible jobs.
/// </param>
public sealed record Report(
    RunTotals Summary,
    DateTimeOffset? Oldest,
    ImmutableArray<Bucket> Buckets,
    JobActivity Activity);
