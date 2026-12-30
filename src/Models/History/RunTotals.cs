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
    int Scheduled)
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
    public ScheduleTotals Schedule
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(value));
    } = new(Scheduled, 0, 0);
}
