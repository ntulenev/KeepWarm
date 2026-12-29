namespace KeepWarm.Transport;

/// <summary>
/// Sets or ends a portal maintenance window.
/// </summary>
/// <param name="Portal">
/// Portal name.
/// </param>
/// <param name="Starts">
/// Start time or now.
/// </param>
/// <param name="Ends">
/// End time or null to clear.
/// </param>
public sealed record WindowChange(
    string Portal,
    DateTimeOffset? Starts,
    DateTimeOffset? Ends);
