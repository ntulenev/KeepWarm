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

    private const int MIN = 10;
    private const int MAX = 86400;
}
