using System.Collections.Immutable;

namespace KeepWarm.Models;

/// <summary>
/// Retained certificate and latency evidence for one comparable health period.
/// </summary>
public sealed record RiskEvidence
{
    /// <summary>
    /// Evaluates the bounded sample without changing any run outcomes.
    /// </summary>
    /// <param name="since">
    /// First comparable health revision.
    /// </param>
    /// <param name="policy">
    /// Effective shared thresholds.
    /// </param>
    /// <param name="observed">
    /// Time of the latest verified certificate observation.
    /// </param>
    /// <param name="expires">
    /// Expiry time on the observed certificate.
    /// </param>
    /// <param name="samples">
    /// Recent scheduled durations, newest first. Null breaks a streak.
    /// </param>
    public RiskEvidence(Revision since, RiskPolicy policy, DateTimeOffset? observed,
        DateTimeOffset? expires, ImmutableArray<long?> samples)
    {
        ArgumentNullException.ThrowIfNull(policy);
        if (since.Value <= 0 || observed.HasValue != expires.HasValue)
        {
            throw new ArgumentException("Incomplete risk observation.");
        }
        Since = since;
        Policy = policy;
        Observed = observed;
        Expires = expires;
        Latency = LatencyTrend.Assess(samples, policy);
    }

    /// <summary>
    /// Reports remaining calendar time on the last verified certificate.
    /// </summary>
    /// <param name="now">
    /// Current instant, independent of the report window.
    /// </param>
    public CertificateRisk? CertificateAt(DateTimeOffset now) =>
        Expires is { } expires ? new(expires - now, Policy) : null;

    /// <summary>
    /// Boundary for the current target and checks.
    /// </summary>
    public Revision Since { get; }

    /// <summary>
    /// Thresholds applied to the evidence.
    /// </summary>
    public RiskPolicy Policy { get; }

    /// <summary>
    /// Completion time of the latest verified exchange.
    /// </summary>
    public DateTimeOffset? Observed { get; }

    /// <summary>
    /// Certificate expiry recorded at that exchange.
    /// </summary>
    public DateTimeOffset? Expires { get; }

    /// <summary>
    /// Rolling latency assessment.
    /// </summary>
    public LatencyTrend Latency { get; }
}
