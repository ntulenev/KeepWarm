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
            _ => throw new InvalidFieldException("window", "Use 1h, 6h or 24h.")
        };
        return new(now.AddHours(-hours), now, TimeSpan.FromMinutes(step));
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
}
