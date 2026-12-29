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
public sealed record AlertChange(
    bool Enabled,
    int Threshold);
