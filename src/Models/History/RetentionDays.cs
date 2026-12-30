namespace KeepWarm.Models;

/// <summary>
/// Number of whole UTC days retained.
/// </summary>
public sealed record RetentionDays
{
    /// <summary>
    /// Checks the days before use.
    /// </summary>
    /// <param name="value">
    /// Requested days.
    /// </param>
    public RetentionDays(int value)
    {
        Value = value is >= 1 and <= LIMIT
            ? value
            : throw new InvalidFieldException("days", "Choose 1 to 365 whole days.");
    }

    /// <summary>
    /// Number of whole UTC days retained.
    /// </summary>
    public int Value { get; }

    private const int LIMIT = 365;
}
