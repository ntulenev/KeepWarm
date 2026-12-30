namespace KeepWarm.Transport;

/// <summary>
/// Global alert configuration.
/// </summary>
/// <param name="Enabled">
/// Whether to send alerts.
/// </param>
/// <param name="Threshold">
/// Consecutive failures required.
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
public sealed record AlertChange(
    bool Enabled,
    int Threshold,
    bool? Daily = null,
    bool? Weekly = null,
    bool? Missed = null,
    bool? Resumed = null,
    bool? Certificates = null);
