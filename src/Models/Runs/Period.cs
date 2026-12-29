namespace KeepWarm.Models;

/// <summary>
/// Half-open reporting range ending at the shared UTC cutoff.
/// </summary>
/// <param name="From">
/// Inclusive lower bound.
/// </param>
/// <param name="To">
/// Exclusive upper bound.
/// </param>
/// <param name="Step">
/// Chart bucket width.
/// </param>
public sealed record Period(
    DateTimeOffset From,
    DateTimeOffset To,
    TimeSpan Step)
{
    /// <summary>
    /// Builds a supported reporting window.
    /// </summary>
    /// <param name="window">
    /// Requested duration.
    /// </param>
    /// <param name="now">
    /// Server cutoff.
    /// </param>
    /// <returns>
    /// Selected window and bucket size.
    /// </returns>
    public static Period Select(string? window, DateTimeOffset now)
    {
        const int mediumHours = 6, day = 24, mediumStep = 5, dayStep = 15;
        var (hours, step) = window switch
        {
            null or "1h" => (1, 1),
            "6h" => (mediumHours, mediumStep),
            "24h" => (day, dayStep),
            "7d" => (day * Retention.WEEK, (int)TimeSpan.FromHours(1).TotalMinutes),
            _ => throw new InvalidFieldException("window", "Use 1h, 6h, 24h or 7d.")
        };
        if (now.UtcTicks < TimeSpan.FromHours(hours).Ticks)
        {
            throw new InvalidFieldException("to", "Choose a later end time.");
        }

        return new(now.AddHours(-hours), now, TimeSpan.FromMinutes(step));
    }

    /// <summary>
    /// Builds custom UTC ranges with bounded chart density.
    /// </summary>
    /// <param name="from">
    /// Start time.
    /// </param>
    /// <param name="to">
    /// End time.
    /// </param>
    /// <returns>
    /// Resolved custom range.
    /// </returns>
    public static Period Custom(DateTimeOffset from, DateTimeOffset to)
    {
        const int maxBuckets = 168;
        if (from >= to || (to - from).TotalDays > MAX_DAYS)
        {
            throw new InvalidFieldException("from", "Choose a positive range up to 365 days.");
        }

        var minutes = Math.Max(1, Math.Ceiling((to - from).TotalMinutes / maxBuckets));
        return new(from.ToUniversalTime(), to.ToUniversalTime(), TimeSpan.FromMinutes(minutes));
    }

    /// <summary>
    /// Tests the event time against the interval.
    /// </summary>
    /// <param name="run">
    /// Completed or skipped event.
    /// </param>
    /// <returns>
    /// Whether the event is in range.
    /// </returns>
    public bool Includes(Run run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return run.Time >= From && run.Time < To;
    }

    private const int MAX_DAYS = 365;
}
