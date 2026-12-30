using System.Collections.Immutable;

namespace KeepWarm.Models;

/// <summary>
/// Consecutive failures for a single job, newest first. Historical rows may
/// predate the introduction of event links.
/// </summary>
public sealed record IncidentState
{
    /// <summary>
    /// Restores the retained streak and optional notification links.
    /// </summary>
    /// <param name="job">
    /// Job owning the incident.
    /// </param>
    /// <param name="failures">
    /// Retained failure times in arrival order, newest first.
    /// </param>
    /// <param name="opened">
    /// Whether the threshold was previously reached.
    /// </param>
    /// <param name="opening">
    /// Event which opened the incident, if recorded.
    /// </param>
    /// <param name="lastFailure">
    /// Latest failure link, if recorded.
    /// </param>
    public IncidentState(JobId job, ImmutableArray<DateTimeOffset> failures,
        bool opened = false, RunId? opening = null, RunId? lastFailure = null)
    {
        if (job.Value == Guid.Empty || failures.IsDefault ||
            failures.Length > FailureThreshold.LIMIT || opening?.Value == Guid.Empty ||
            lastFailure?.Value == Guid.Empty || (!opened && opening != null) ||
            (failures.IsEmpty && (opened || lastFailure != null)))
        {
            throw new ArgumentException("Incompatible incident history.", nameof(failures));
        }

        Job = job;
        Failures = failures;
        Opened = opened;
        Opening = opening;
        LastFailure = lastFailure;
    }

    /// <summary>
    /// Evaluates one newly persisted run against the effective alert policy.
    /// </summary>
    /// <param name="run">
    /// Newly accepted metric.
    /// </param>
    /// <param name="healthSince">
    /// Earliest comparable job revision.
    /// </param>
    /// <param name="threshold">
    /// Configured failure threshold, absent when alerts are off.
    /// </param>
    /// <param name="floor">
    /// Earliest retained instant.
    /// </param>
    /// <param name="maintenance">
    /// Fallback maintenance status for older completion records.
    /// </param>
    public IncidentTransition Apply(Run run, Revision healthSince,
        FailureThreshold? threshold, DateTimeOffset floor, bool maintenance)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (run.JobId != Job || healthSince.Value <= 0)
        {
            throw new ArgumentException("Incompatible job or revision.", nameof(run));
        }

        if (threshold == null || run.Revision.Value < healthSince.Value ||
            run.Time < floor || (run.InMaintenance ?? maintenance) ||
            run.Outcome.Value is not (RunOutcome.SUCCESS or RunOutcome.FAILURE))
        {
            return new(this, this, run, null);
        }

        var recent = Failures.Where(time => time >= floor).ToArray();
        var wasOpen = Opened && recent.Length > 0;
        if (run.Outcome.Value == RunOutcome.SUCCESS)
        {
            if (Failures.IsEmpty)
            {
                return new(this, this, run, null);
            }
            return new(this, new(Job, []), run, wasOpen ? DeliveryKind.Recovered : null);
        }

        var opening = !wasOpen && recent.Length + 1 >= threshold.Value;
        var next = new IncidentState(Job,
            [run.Time, .. recent.Take(FailureThreshold.LIMIT - 1)],
            wasOpen || opening, opening ? run.Id : wasOpen ? Opening : null, run.Id);
        return new(this, next, run, opening ? DeliveryKind.Opened : null);
    }

    /// <summary>
    /// Owning schedule.
    /// </summary>
    public JobId Job { get; }

    /// <summary>
    /// Recent failures retained for future threshold checks.
    /// </summary>
    public ImmutableArray<DateTimeOffset> Failures { get; }

    /// <summary>
    /// Whether a new failure belongs to an existing incident.
    /// </summary>
    public bool Opened { get; }

    /// <summary>
    /// Opening event retained for notification and timeline links.
    /// </summary>
    public RunId? Opening { get; }

    /// <summary>
    /// Most recent failure retained for the recovery link.
    /// </summary>
    public RunId? LastFailure { get; }
}
