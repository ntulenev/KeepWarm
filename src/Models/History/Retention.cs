namespace KeepWarm.Models;

/// <summary>
/// History policy shared by all schedules.
/// </summary>
/// <param name="Days">
/// Rolling UTC days retained.
/// </param>
/// <param name="Coverage">
/// Start of reliable recording.
/// </param>
/// <param name="Floor">
/// Irreversible boundary after shortening history.
/// </param>
public sealed record Retention(
    int Days,
    DateTimeOffset Coverage,
    DateTimeOffset Floor)
{
    /// <summary>
    /// Validated number of whole days of history.
    /// </summary>
    public int Days { get; } = CheckedDays(Days);

    /// <summary>
    /// Calculates the irreversible boundary before applying a change.
    /// </summary>
    /// <param name="days">
    /// Proposed days.
    /// </param>
    /// <param name="now">
    /// Server timestamp.
    /// </param>
    /// <returns>
    /// Earliest readable timestamp after the change.
    /// </returns>
    public DateTimeOffset Boundary(int days, DateTimeOffset now)
    {
        var proposed = now.AddDays(-CheckedDays(days));
        var existing = Cutoff(now);
        return proposed > existing ? proposed : existing;
    }

    /// <summary>
    /// Computes the oldest readable event.
    /// </summary>
    /// <param name="now">
    /// Current UTC time.
    /// </param>
    /// <returns>
    /// Inclusive lower limit.
    /// </returns>
    public DateTimeOffset Cutoff(DateTimeOffset now) =>
        now.AddDays(-Days) > Floor ? now.AddDays(-Days) : Floor;

    /// <summary>
    /// Validates the retention requested by an administrator.
    /// </summary>
    /// <param name="days">
    /// Requested number of whole days.
    /// </param>
    public static void Validate(int days)
    {
        const int longest = 365;
        if (days is < 1 or > longest)
        {
            throw new InvalidFieldException("days", "Choose 1 to 365 whole days.");
        }
    }

    private static int CheckedDays(int days)
    {
        Validate(days);
        return days;
    }

    /// <summary>
    /// Initial retention period in days.
    /// </summary>
    public const int WEEK = 7;
}
