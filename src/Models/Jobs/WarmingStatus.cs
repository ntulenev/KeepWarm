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
public sealed record WarmingStatus(string State, string? Reason, ScheduleEvidence? Evidence)
{
    /// <summary>
    /// Whether this check belongs on the attention list.
    /// </summary>
    public bool Attention => State == "overdue" ||
        (State == "degraded" && (Evidence?.Outcome != RunOutcome.SKIPPED ||
            Evidence.AttemptOutcome is RunOutcome.FAILURE or RunOutcome.CANCELLED)) ||
        (State == "unknown" && Reason != "waiting");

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
            return new("paused", null, evidence);
        }

        if (snapshot.Windows.Any(w => w.Portal == spec.Portal && w.Includes(snapshot.Now)))
        {
            return new("maintenance", "maintenance", evidence);
        }

        if (!reliable)
        {
            return new("unknown", "history", evidence);
        }

        if (evidence == null || evidence.SlotRevision.Value < job.Job.CadenceSince.Value)
        {
            var deadline = job.Job.FirstExpected?.AddSeconds(spec.Timeout.Seconds) + _grace;
            var reason = deadline < snapshot.Now ? "gap" : "waiting";
            return new("unknown", reason, evidence == null ? null : evidence with { Missed = 0 });
        }

        var recent = TimeSpan.FromSeconds(spec.Interval.Seconds + spec.Timeout.Seconds) + _grace;
        if (snapshot.Now - evidence.Due > recent)
        {
            return new("unknown", "gap", evidence);
        }

        if (evidence.Reason == "maintenance")
        {
            return new("unknown", "waiting", evidence);
        }

        if (evidence.Missed >= MISSED_LIMIT)
        {
            return new("overdue", evidence.Reason, evidence);
        }

        return evidence.Outcome == RunOutcome.SUCCESS
            ? new("healthy", null, evidence)
            : new("degraded", evidence.Reason ?? evidence.Outcome, evidence);
    }

    private const int MISSED_LIMIT = 2;
    private static readonly TimeSpan _grace = TimeSpan.FromSeconds(5);
}
