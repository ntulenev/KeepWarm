namespace KeepWarm.Models;

/// <summary>
/// Identity of one host process.
/// </summary>
/// <param name="Value">
/// Unique process identity.
/// </param>
public readonly record struct InstanceId(
    Guid Value);
