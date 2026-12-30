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
/// <param name="Resumed">
/// Notify when scheduler monitoring resumes after a gap.
/// </param>
/// <param name="Certificates">
/// Notify when a verified certificate enters the warning or urgent window.
/// </param>
public sealed record AlertPreferences(
    bool Enabled,
    FailureThreshold Threshold,
    bool? Daily = null,
    bool? Weekly = null,
    bool? Missed = null,
    bool? Resumed = null,
    bool? Certificates = null)
{
    /// <summary>
    /// Requires a delivery destination before enabling notifications.
    /// </summary>
    /// <param name="configured">
    /// Whether the host can deliver notifications.
    /// </param>
    public void ValidateDelivery(bool configured)
    {
        if (!configured && (Enabled || Daily == true || Weekly == true || Missed == true ||
            Resumed == true || Certificates == true))
        {
            throw new RejectedException(RejectionCode.WebhookMissing);
        }
    }

    /// <summary>
    /// Validated incident threshold.
    /// </summary>
    public FailureThreshold Threshold { get; } = Threshold ??
        throw new ArgumentNullException(nameof(Threshold));
}
