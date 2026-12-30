namespace KeepWarm.Models;

/// <summary>
/// Time left on a previously verified certificate at report time.
/// </summary>
public sealed record CertificateRisk
{
    /// <summary>
    /// Compares exact durations before rounding remaining days for display.
    /// </summary>
    /// <param name="remaining">
    /// Time until the end of certificate validity.
    /// </param>
    /// <param name="policy">
    /// Current renewal thresholds.
    /// </param>
    internal CertificateRisk(TimeSpan remaining, RiskPolicy policy)
    {
        Days = (int)Math.Ceiling(remaining.TotalDays);
        Expired = remaining <= TimeSpan.Zero;
        Critical = remaining <= TimeSpan.FromDays(policy.CriticalDays);
        Warning = remaining <= TimeSpan.FromDays(policy.WarningDays);
    }

    /// <summary>
    /// Days until expiry, rounded up.
    /// </summary>
    public int Days { get; }

    /// <summary>
    /// Whether the recorded expiry is in the past or due now.
    /// </summary>
    public bool Expired { get; }

    /// <summary>
    /// Whether the urgent threshold has been reached.
    /// </summary>
    public bool Critical { get; }

    /// <summary>
    /// Whether the renewal threshold has been reached.
    /// </summary>
    public bool Warning { get; }
}
