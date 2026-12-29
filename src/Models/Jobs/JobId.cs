namespace KeepWarm.Models;

/// <summary>
/// Identifies one persisted schedule.
/// </summary>
/// <param name="Value">
/// Stable job identifier.
/// </param>
public readonly record struct JobId(
    Guid Value);
