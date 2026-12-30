namespace KeepWarm.Models;

/// <summary>
/// Identifies a committed version of a schedule.
/// </summary>
/// <param name="Value">
/// Monotonically increasing version.
/// </param>
public readonly record struct Revision(
    long Value)
{
    /// <summary>
    /// Validated identifier value.
    /// </summary>
    public long Value { get; } = Value > 0 ? Value :
        throw new InvalidFieldException("revision", "Use a positive revision.");
}
