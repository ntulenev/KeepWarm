namespace KeepWarm.Models;

/// <summary>
/// Identifies a single attempt or skipped slot.
/// </summary>
/// <param name="Value">
/// Event identifier.
/// </param>
public readonly record struct RunId(
    Guid Value);
