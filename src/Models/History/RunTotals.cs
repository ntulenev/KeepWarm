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
/// <param name="Schedule">
/// Recorded scheduled outcomes.
/// </param>
public sealed record RunTotals(
    Statistics Statistics,
    int Manual,
    ScheduleTotals Schedule)
{
    /// <summary>
    /// Outcome measurements for this window.
    /// </summary>
    public Statistics Statistics { get; } =
        Statistics ?? throw new ArgumentNullException(nameof(Statistics));

    /// <summary>
    /// Manual attempts in this window.
    /// </summary>
    public int Manual { get; } = Manual >= 0 ? Manual :
        throw new ArgumentOutOfRangeException(nameof(Manual));

    /// <summary>
    /// Scheduled attempts, excluding skipped slots.
    /// </summary>
    public int Scheduled => Schedule.Attempted;

    /// <summary>
    /// Recorded scheduled outcomes in this same reporting window.
    /// </summary>
    public ScheduleTotals Schedule { get; } = Validate(Statistics, Manual, Schedule);

    private static ScheduleTotals Validate(Statistics stats, int manual, ScheduleTotals schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        var attempts = (long)stats.Success + stats.Failed + stats.Cancelled;
        if ((long)manual + schedule.Attempted != attempts ||
            schedule.Succeeded > stats.Success || stats.Success - schedule.Succeeded > manual ||
            schedule.Missed > stats.Skipped)
        {
            throw new ArgumentException("Scheduled and overall totals disagree.", nameof(schedule));
        }
        return schedule;
    }
}
