namespace KeepWarm.Models;

/// <summary>
/// Accepted job or attempt.
/// </summary>
/// <param name="Definition">
/// Current configuration.
/// </param>
/// <param name="Run">
/// Accepted manual attempt.
/// </param>
public sealed record Receipt(
    Definition? Definition,
    RunId? Run);
