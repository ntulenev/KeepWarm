namespace KeepWarm.Models;

/// <summary>
/// Observed outcomes over one selected window.
/// </summary>
/// <param name="Success">
/// Successful exchanges.
/// </param>
/// <param name="Failed">
/// Failed attempts.
/// </param>
/// <param name="Skipped">
/// Missed slots.
/// </param>
/// <param name="Cancelled">
/// Shutdown cancellations.
/// </param>
/// <param name="Rate">
/// Percentage of completed attempts that succeeded.
/// </param>
/// <param name="Average">
/// Mean elapsed milliseconds.
/// </param>
/// <param name="P95">
/// Nearest rank p95 duration.
/// </param>
public sealed record Statistics(
    int Success,
    int Failed,
    int Skipped,
    int Cancelled,
    double? Rate,
    double? Average,
    long? P95)
{
    /// <summary>
    /// Calculates latency and rates over individual completed exchanges.
    /// </summary>
    /// <param name="events">
    /// Window of redacted observations.
    /// </param>
    /// <returns>
    /// Observed statistics, with nulls when empty.
    /// </returns>
    public static Statistics Measure(IEnumerable<Run> events)
    {
        ArgumentNullException.ThrowIfNull(events);
        const int percent = 100;
        const double percentile = .95;
        int success = 0, failed = 0, skipped = 0, cancelled = 0;
        var times = new List<long>();
        foreach (var run in events)
        {
            switch (run.Outcome.Value)
            {
                case RunOutcome.SKIPPED:
                    skipped++;
                    continue;
                case RunOutcome.CANCELLED:
                    cancelled++;
                    continue;
                case RunOutcome.SUCCESS:
                    success++;
                    break;
                case RunOutcome.FAILURE:
                    failed++;
                    break;
                default:
                    continue;
            }
            times.Add(run.Result!.DurationMs);
        }
        times.Sort();
        var count = times.Count;
        return new(success, failed, skipped, cancelled,
            count == 0 ? null : Math.Round((double)success * percent / count, 1),
            count == 0 ? null : Math.Round(times.Average(), 1),
            count == 0 ? null : times[(int)Math.Ceiling(count * percentile) - 1]);
    }
}
