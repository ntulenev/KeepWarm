namespace KeepWarm.Models;

/// <summary>
/// The delay between scheduled slots, in whole seconds.
/// </summary>
public sealed record ScheduleInterval
{
    /// <summary>
    /// Validates the intervalSeconds input.
    /// </summary>
    /// <param name="seconds">
    /// Proposed duration in seconds.
    /// </param>
    public ScheduleInterval(int seconds)
    {
        Seconds = seconds is >= MIN and <= MAX ? seconds :
            throw new InvalidFieldException("intervalSeconds", "Use 10 to 86400 whole seconds.");
    }

    /// <summary>
    /// Validated duration in whole seconds.
    /// </summary>
    public int Seconds { get; }

    /// <summary>
    /// Finds the first slot on a saved cadence at or after a boundary.
    /// </summary>
    /// <param name="anchor">
    /// Earliest candidate slot.
    /// </param>
    /// <param name="boundary">
    /// Inclusive lower bound.
    /// </param>
    public DateTimeOffset AtOrAfter(DateTimeOffset anchor, DateTimeOffset boundary)
    {
        if (anchor >= boundary)
        {
            return anchor;
        }

        var period = TimeSpan.FromSeconds(Seconds).Ticks;
        var remainder = (boundary - anchor).Ticks % period;
        return remainder == 0 ? boundary : boundary.AddTicks(period - remainder);
    }

    private const int MIN = 10;
    private const int MAX = 86400;
}
