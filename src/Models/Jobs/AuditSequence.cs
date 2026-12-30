namespace KeepWarm.Models;

/// <summary>
/// Positive position in the change log.
/// </summary>
public sealed record AuditSequence
{
    /// <summary>
    /// Checks the before before use.
    /// </summary>
    /// <param name="value">
    /// Requested before.
    /// </param>
    public AuditSequence(long value)
    {
        Value = value is >= 1
            ? value
            : throw new InvalidFieldException("before", "Use a positive change sequence.");
    }

    /// <summary>
    /// Positive position in the change log.
    /// </summary>
    public long Value { get; }
}
