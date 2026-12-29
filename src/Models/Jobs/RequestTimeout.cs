namespace KeepWarm.Models;

/// <summary>
/// The time budget for one request, in whole seconds.
/// </summary>
public sealed record RequestTimeout
{
    /// <summary>
    /// Validates the timeoutSeconds input.
    /// </summary>
    /// <param name="seconds">
    /// Proposed duration in seconds.
    /// </param>
    public RequestTimeout(int seconds)
    {
        Seconds = seconds is >= MIN and <= MAX ? seconds :
            throw new InvalidFieldException("timeoutSeconds", "Use 1 to 120 whole seconds.");
    }

    /// <summary>
    /// Validated duration in whole seconds.
    /// </summary>
    public int Seconds { get; }

    private const int MIN = 1;
    private const int MAX = 120;
}
