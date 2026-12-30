namespace KeepWarm.Models;

/// <summary>
/// A validated failure rule and optional changes to independent alert switches.
/// </summary>
/// <param name="Enabled">
/// Evaluate HTTP failure incidents.
/// </param>
/// <param name="Threshold">
/// Opening threshold.
/// </param>
/// <param name="Daily">
/// Optional daily digest switch.
/// </param>
/// <param name="Weekly">
/// Optional weekly digest switch.
/// </param>
/// <param name="Missed">
/// Optional missed-check warning switch.
/// </param>
public sealed record AlertPreferences(
    bool Enabled,
    FailureThreshold Threshold,
    bool? Daily = null,
    bool? Weekly = null,
    bool? Missed = null)
{
    /// <summary>
    /// Validated incident threshold.
    /// </summary>
    public FailureThreshold Threshold { get; } = Threshold ??
        throw new ArgumentNullException(nameof(Threshold));
}
