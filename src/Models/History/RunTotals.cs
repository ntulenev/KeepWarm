namespace KeepWarm.Models;

/// <summary>
/// Aggregate measurements over a selected time range.
/// </summary>
/// <param name="Statistics">
/// Counts and latency measurements.
/// </param>
/// <param name="Manual">
/// Manual attempts.
/// </param>
/// <param name="Scheduled">
/// Scheduled attempts excluding skips.
/// </param>
public sealed record RunTotals(
    Statistics Statistics,
    int Manual,
    int Scheduled);
