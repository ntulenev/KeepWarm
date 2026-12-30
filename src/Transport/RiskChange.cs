using KeepWarm.Models;

namespace KeepWarm.Transport;

/// <summary>
/// Administrative form for proactive monitoring.
/// </summary>
/// <param name="Revision">
/// Expected version.
/// </param>
/// <param name="WarningDays">
/// Certificate renewal warning window.
/// </param>
/// <param name="CriticalDays">
/// Urgent renewal window.
/// </param>
/// <param name="SlowChecks">
/// Consecutive slow checks required.
/// </param>
public sealed record RiskChange(long Revision, int WarningDays, int CriticalDays, int SlowChecks)
{
    /// <summary>
    /// Creates a validated policy for the next revision.
    /// </summary>
    public RiskPolicy Parse() =>
        new(Models.Revision.Next(new(Revision)), WarningDays, CriticalDays, SlowChecks);

    /// <summary>
    /// Returns the editable settings for the next update.
    /// </summary>
    /// <param name="policy">
    /// Current saved policy.
    /// </param>
    public static RiskChange From(RiskPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        return new(policy.Revision.Value, policy.WarningDays, policy.CriticalDays, policy.SlowChecks);
    }
}
