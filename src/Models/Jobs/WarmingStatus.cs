namespace KeepWarm.Models;

/// <summary>
/// Current schedule health, independent of the selected reporting window.
/// </summary>
/// <param name="State">
/// Operator-facing status code.
/// </param>
/// <param name="Reason">
/// Explanation derived from retained evidence or current operating conditions.
/// </param>
/// <param name="Evidence">
/// Scheduled observations only. Manual calls do not clear a warning.
/// </param>
public sealed record WarmingStatus(PublicStatus State, HealthReason? Reason, ScheduleEvidence? Evidence)
{
    /// <summary>
    /// Whether this check belongs on the attention list.
    /// </summary>
    public bool Attention => State.Value == "overdue" ||
        (State.Value == "degraded" && (Evidence?.Outcome.Value != RunOutcome.SKIPPED ||
            Evidence.AttemptOutcome?.Value is RunOutcome.FAILURE or RunOutcome.CANCELLED)) ||
        (State.Value == "unknown" && Reason?.Value != "waiting");

    /// <summary>
    /// Classifies one live job without inventing results for unobserved slots.
    /// </summary>
    /// <param name="job">
    /// Current job state.
    /// </param>
    /// <param name="snapshot">
    /// Clock, startup time and active maintenance windows.
    /// </param>
    /// <param name="evidence">
    /// Last retained scheduled observations from the current target.
    /// </param>
    /// <param name="reliable">
    /// Whether the metric writer can supply current results.
    /// </param>
    public static WarmingStatus Inspect(JobView job, Snapshot snapshot,
        ScheduleEvidence? evidence, bool reliable)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(snapshot);
        var spec = job.Job.Spec;
        if (!spec.Enabled)
        {
            return new(new("paused"), null, evidence);
        }

        if (snapshot.Windows.Any(w => w.Portal == spec.Portal && w.Includes(snapshot.Now)))
        {
            return new(new("maintenance"), new("maintenance"), evidence);
        }

        if (!reliable)
        {
            return new(new("unknown"), new("history"), evidence);
        }

        if (evidence == null || evidence.SlotRevision.Value < job.Job.CadenceSince.Value)
        {
            var deadline = job.Job.FirstExpected?.AddSeconds(spec.Timeout.Seconds) + _grace;
            var reason = deadline < snapshot.Now ? "gap" : "waiting";
            return new(new("unknown"), new(reason), evidence == null ? null : evidence with { Missed = 0 });
        }

        var recent = TimeSpan.FromSeconds(spec.Interval.Seconds + spec.Timeout.Seconds) + _grace;
        if (snapshot.Now - evidence.Due > recent)
        {
            return new(new("unknown"), new("gap"), evidence);
        }

        if (evidence.Reason?.Value == "maintenance")
        {
            return new(new("unknown"), new("waiting"), evidence);
        }

        if (evidence.Missed >= MISSED_LIMIT)
        {
            return new(new("overdue"), evidence.Reason is { } reasonCode ? new(reasonCode.Value) : null, evidence);
        }

        return evidence.Outcome.Value == RunOutcome.SUCCESS
            ? new(new("healthy"), null, evidence)
            : new(new("degraded"), new(evidence.Reason?.Value ?? evidence.Outcome.Value), evidence);
    }

    private const int MISSED_LIMIT = 2;
    private static readonly TimeSpan _grace = TimeSpan.FromSeconds(5);
}
