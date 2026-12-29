namespace KeepWarm.Models;

/// <summary>
/// Validated request deadline.
/// </summary>
/// <param name="seconds">
/// Whole seconds.
/// </param>
public sealed class RequestTimeout(int seconds)
{
    /// <summary>
    /// Number of seconds in the validated duration.
    /// </summary>
    public int Seconds { get; } = seconds is >= MIN and <= MAX ? seconds :
        throw new InvalidFieldException("timeoutSeconds", "Use 1 to 120 whole seconds.");

    private const int MIN = 1;
    private const int MAX = 120;
}
