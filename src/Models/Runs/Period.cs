namespace KeepWarm.Models;

/// <summary>
/// Half-open reporting range ending at the shared UTC cutoff.
/// </summary>
public sealed record Period
{
    /// <summary>
    /// Validates a nonempty reporting window and a whole-second bucket width.
    /// </summary>
    /// <param name="from">
    /// Inclusive start.
    /// </param>
    /// <param name="to">
    /// Exclusive end.
    /// </param>
    /// <param name="step">
    /// Chart bucket width.
    /// </param>
    public Period(DateTimeOffset from, DateTimeOffset to, TimeSpan step)
        : this(from, to, step, false)
    {
        if (from >= to || (to - from).TotalDays > MAX_DAYS ||
            (to - from) / step > MAX_BUCKETS)
        {
            throw new InvalidFieldException("from", "Choose a positive, bounded chart range.");
        }
    }

    private Period(DateTimeOffset from, DateTimeOffset to, TimeSpan step, bool lookup)
    {
        if (from > to || step.Ticks < TimeSpan.TicksPerSecond ||
            step.Ticks % TimeSpan.TicksPerSecond != 0 || step.TotalSeconds > int.MaxValue)
        {
            throw new InvalidFieldException("period", "Invalid range or chart step.");
        }

        From = from.ToUniversalTime();
        To = to.ToUniversalTime();
        Step = step;
        IsLookup = lookup;
    }

    /// <summary>
    /// Creates a direct event lookup across retained history.
    /// </summary>
    /// <param name="now">
    /// Exclusive upper bound.
    /// </param>
    public static Period Lookup(DateTimeOffset now) =>
        new(DateTimeOffset.UnixEpoch, now, TimeSpan.FromDays(1), true);

    /// <summary>
    /// Intersects the range with retention, allowing an empty intersection.
    /// </summary>
    /// <param name="cutoff">
    /// Earliest retained instant.
    /// </param>
    public Period RetainedFrom(DateTimeOffset cutoff) =>
        cutoff <= From ? this : new(cutoff < To ? cutoff : To, To, Step, IsLookup);

    /// <summary>
    /// Inclusive UTC start.
    /// </summary>
    public DateTimeOffset From { get; }

    /// <summary>
    /// Exclusive UTC end.
    /// </summary>
    public DateTimeOffset To { get; }

    /// <summary>
    /// Width of a chart bucket.
    /// </summary>
    public TimeSpan Step { get; }

    /// <summary>
    /// Whether a single event identifier is required.
    /// </summary>
    internal bool IsLookup { get; }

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
        if (from >= to || (to - from).TotalDays > MAX_DAYS)
        {
            throw new InvalidFieldException("from", "Choose a positive range up to 365 days.");
        }

        var minutes = Math.Max(1, Math.Ceiling((to - from).TotalMinutes / MAX_BUCKETS));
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

    private const int MAX_BUCKETS = 168;
    private const int MAX_DAYS = 365;
}
