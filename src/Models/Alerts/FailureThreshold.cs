namespace KeepWarm.Models;

/// <summary>
/// Number of consecutive failures needed to open an incident.
/// </summary>
public sealed record FailureThreshold
{
    /// <summary>
    /// Checks the threshold before use.
    /// </summary>
    /// <param name="value">
    /// Requested threshold.
    /// </param>
    public FailureThreshold(int value)
    {
        Value = value is >= 1 and <= LIMIT
            ? value
            : throw new InvalidFieldException("threshold", "Choose 1 to 100 consecutive failures.");
    }

    /// <summary>
    /// Number of consecutive failures needed to open an incident.
    /// </summary>
    public int Value { get; }

    /// <summary>
    /// Largest supported threshold and maximum retained streak length.
    /// </summary>
    internal const int LIMIT = 100;
}
