namespace KeepWarm.Models;

/// <summary>
/// Identifies a committed version of a schedule.
/// </summary>
/// <param name="Value">
/// Monotonically increasing version.
/// </param>
public readonly record struct Revision(
    long Value);
