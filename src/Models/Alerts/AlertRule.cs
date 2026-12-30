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
/// <param name="Daily">
/// Daily summary preference.
/// </param>
/// <param name="Weekly">
/// Weekly summary preference.
/// </param>
/// <param name="Missed">
/// Notify on sustained unexpected skips.
/// </param>
/// <param name="Resumed">
/// Notify when scheduler monitoring resumes after a gap.
/// </param>
/// <param name="Certificates">
/// Notify when a verified certificate enters the warning or urgent window.
/// </param>
public sealed record AlertRule(
    bool Enabled,
    FailureThreshold Threshold,
    long Pending,
    long Failed,
    bool Daily = false,
    bool Weekly = false,
    bool Missed = false,
    bool Resumed = false,
    bool Certificates = false);
