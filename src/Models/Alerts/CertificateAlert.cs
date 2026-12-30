namespace KeepWarm.Models;

/// <summary>
/// A single renewal reminder based on the latest verified expiry for an enabled job.
/// </summary>
public sealed class CertificateAlert
{
    private CertificateAlert(Definition job, RiskPolicy policy, DateTimeOffset expires, DeliveryEvent item)
    {
        Job = job.Id;
        Version = job.Revision;
        Portal = job.Spec.Portal;
        Policy = policy.Revision;
        Expires = expires;
        Item = item;
    }

    /// <summary>
    /// Allows one warning and one escalation. An urgent first reading skips the warning.
    /// </summary>
    /// <param name="job">
    /// Current definition matching the retained observation.
    /// </param>
    /// <param name="policy">
    /// Shared warning and urgent thresholds.
    /// </param>
    /// <param name="expires">
    /// Expiry of the most recently verified certificate.
    /// </param>
    /// <param name="now">
    /// Time of this inspection.
    /// </param>
    /// <param name="previous">
    /// Highest reminder already reserved for this expiry and health period.
    /// </param>
    public static CertificateAlert? Evaluate(Definition job, RiskPolicy policy, DateTimeOffset expires,
        DateTimeOffset now, DeliveryKind? previous)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(policy);
        if (previous != null && previous != DeliveryKind.CertificateWarning && previous != DeliveryKind.CertificateUrgent)
        {
            throw new InvalidFieldException("kind", "Expected a certificate reminder.");
        }

        if (!job.Spec.Enabled || job.Spec.Target.Address.Scheme != Uri.UriSchemeHttps ||
            previous == DeliveryKind.CertificateUrgent)
        {
            return null;
        }

        var risk = new CertificateRisk(expires - now, policy);
        if (!risk.Warning || (previous != null && !risk.Critical))
        {
            return null;
        }

        var kind = risk.Critical ? DeliveryKind.CertificateUrgent : DeliveryKind.CertificateWarning;
        return new(job, policy, expires, new(new(Guid.NewGuid().ToString()), kind, now));
    }

    /// <summary>
    /// Schedule being checked.
    /// </summary>
    public JobId Job { get; }

    /// <summary>
    /// Schedule revision to verify at reservation.
    /// </summary>
    public Revision Version { get; }

    /// <summary>
    /// Portal for notification routing.
    /// </summary>
    public PortalName Portal { get; }

    /// <summary>
    /// Revision of the evaluated thresholds.
    /// </summary>
    public Revision Policy { get; }

    /// <summary>
    /// Expiration instant and renewal identity within this job's health period.
    /// </summary>
    public DateTimeOffset Expires { get; }

    /// <summary>
    /// Shared delivery identity for all configured channels.
    /// </summary>
    public DeliveryEvent Item { get; }
}
