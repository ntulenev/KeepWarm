namespace KeepWarm.Models;

/// <summary>
/// Identifies a single attempt or skipped slot.
/// </summary>
/// <param name="Value">
/// Event identifier.
/// </param>
public readonly record struct RunId(
    Guid Value)
{
    /// <summary>
    /// Validated identifier value.
    /// </summary>
    public Guid Value { get; } = Value != Guid.Empty ? Value :
        throw new InvalidFieldException("runId", "Choose a valid event.");
}
