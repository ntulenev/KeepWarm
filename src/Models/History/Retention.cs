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
    /// Checks the reviewed window and confirmation before computing a new floor.
    /// </summary>
    /// <param name="days">
    /// Requested retention.
    /// </param>
    /// <param name="expected">
    /// Retention the operator reviewed.
    /// </param>
    /// <param name="confirmed">
    /// Explicit approval to discard history.
    /// </param>
    /// <param name="now">
    /// Current time.
    /// </param>
    public DateTimeOffset ChangeBoundary(RetentionDays days, RetentionDays expected,
        bool confirmed, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(days);
        ArgumentNullException.ThrowIfNull(expected);
        if (Days != expected)
        {
            throw new RejectedException(RejectionCode.Stale);
        }
        if (days.Value < Days.Value && !confirmed)
        {
            throw new RejectedException(RejectionCode.ConfirmRetention);
        }
        return Boundary(days, now);
    }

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
