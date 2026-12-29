namespace KeepWarm.Models;

/// <summary>
/// Shared incident policy and delivery counters.
/// </summary>
/// <param name="Enabled">
/// Whether to evaluate incidents.
/// </param>
/// <param name="Threshold">
/// Failures required to open an incident.
/// </param>
/// <param name="Pending">
/// Unattempted transitions.
/// </param>
/// <param name="Failed">
/// Unconfirmed notifications.
/// </param>
public sealed record AlertRule(
    bool Enabled,
    int Threshold,
    long Pending,
    long Failed);
