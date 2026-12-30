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
    RetentionDays Days,
    DateTimeOffset Coverage,
    DateTimeOffset Floor)
{
    /// <summary>
    /// Validated number of whole days of history.
    /// </summary>
    public RetentionDays Days { get; } = Days ?? throw new ArgumentNullException(nameof(Days));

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
    public DateTimeOffset Boundary(RetentionDays days, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(days);
        var proposed = now.AddDays(-days.Value);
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
        now.AddDays(-Days.Value) > Floor ? now.AddDays(-Days.Value) : Floor;

    /// <summary>
    /// Initial retention period in days.
    /// </summary>
    public const int WEEK = 7;
}
