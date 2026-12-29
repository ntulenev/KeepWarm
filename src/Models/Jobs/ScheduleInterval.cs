namespace KeepWarm.Models;

/// <summary>
/// Validated fixed interval.
/// </summary>
/// <param name="seconds">
/// Whole seconds.
/// </param>
public sealed class ScheduleInterval(int seconds)
{
    /// <summary>
    /// Number of seconds in the validated duration.
    /// </summary>
    public int Seconds { get; } = seconds is >= MIN and <= MAX ? seconds :
        throw new InvalidFieldException("intervalSeconds", "Use 10 to 86400 whole seconds.");

    private const int MIN = 10;
    private const int MAX = 86400;
}
