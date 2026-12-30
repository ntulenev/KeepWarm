using System.Collections.Immutable;

namespace KeepWarm.Models;

/// <summary>
/// Scheduler coverage for the tracked part of a reporting window.
/// </summary>
public sealed record MonitoringCoverage
{
    /// <summary>
    /// Clips validated, disjoint interruptions to the requested period.
    /// </summary>
    /// <param name="from">
    /// Inclusive lower bound.
    /// </param>
    /// <param name="to">
    /// Exclusive upper bound.
    /// </param>
    /// <param name="gaps">
    /// Validated interruptions from the monitoring log.
    /// </param>
    internal MonitoringCoverage(DateTimeOffset from, DateTimeOffset to,
        ImmutableArray<MonitoringGap> gaps)
    {
        From = from;
        To = to;
        Gaps = [.. gaps.Where(g => g.From < to && g.To > from).Select(g =>
            new MonitoringGap(g.From < from ? from : g.From, g.To > to ? to : g.To, g.Estimated))];
        var duration = (to - from).Ticks;
        var missing = Gaps.Sum(g => (g.To - g.From).Ticks);
        Percentage = Math.Round(PERCENT * (duration - missing) / duration, PRECISION);
    }

    /// <summary>
    /// Start of the tracked time.
    /// </summary>
    public DateTimeOffset From { get; }

    /// <summary>
    /// End of the tracked time.
    /// </summary>
    public DateTimeOffset To { get; }

    /// <summary>
    /// Percentage of tracked wall time outside known interruptions.
    /// </summary>
    public double Percentage { get; }

    /// <summary>
    /// Visible intersections with historical gaps.
    /// </summary>
    public ImmutableArray<MonitoringGap> Gaps { get; }

    private const int PRECISION = 2;
    private const double PERCENT = 100;
}
