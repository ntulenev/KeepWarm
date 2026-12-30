namespace KeepWarm.Models;

/// <summary>
/// Identifies one persisted schedule.
/// </summary>
/// <param name="Value">
/// Stable job identifier.
/// </param>
public readonly record struct JobId(
    Guid Value)
{
    /// <summary>
    /// Validated identifier value.
    /// </summary>
    public Guid Value { get; } = Value != Guid.Empty ? Value :
        throw new InvalidFieldException("jobId", "Choose a valid job.");
}
