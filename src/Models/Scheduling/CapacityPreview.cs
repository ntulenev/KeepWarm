using System.Collections.Immutable;

namespace KeepWarm.Models;

/// <summary>
/// Point-in-time comparison of scheduled starts and available workers.
/// </summary>
/// <param name="Workers">
/// Configured worker count.
/// </param>
/// <param name="Free">
/// Workers currently available.
/// </param>
/// <param name="StaggerSeconds">
/// Configured spacing for new schedules.
/// </param>
/// <param name="Peak">
/// Largest simultaneous group of starts on an affected tick.
/// </param>
/// <param name="Starts">
/// First due time for each requested job, sorted in ascending order.
/// </param>
public sealed record CapacityPreview(int Workers, int Free, int StaggerSeconds,
    int Peak, ImmutableArray<DateTimeOffset> Starts)
{
    /// <summary>
    /// Starts that could miss the busiest tick at the current occupancy.
    /// </summary>
    public int Missed => Math.Max(0, Peak - Free);

    /// <summary>
    /// Active or next maintenance inherited by the draft from its portal.
    /// </summary>
    public Maintenance? Window { get; private init; }

    /// <summary>
    /// Computes the anchor used by both the live registry and the preview.
    /// </summary>
    /// <param name="job">
    /// New definition.
    /// </param>
    /// <param name="now">
    /// Publication time.
    /// </param>
    /// <param name="jobs">
    /// Existing schedules.
    /// </param>
    /// <param name="stagger">
    /// Maximum spacing between starts in seconds.
    /// </param>
    public static DateTimeOffset Anchor(Definition job, DateTimeOffset now,
        IEnumerable<JobView> jobs, int stagger)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(jobs);
        if (!job.Spec.Enabled || stagger == 0)
        {
            return now;
        }

        var interval = job.Spec.Interval.Seconds;
        var phases = jobs
            .Where(s => s.Job.Id != job.Id && s.Next.HasValue && s.Job.Spec.Interval == job.Spec.Interval)
            .Select(s => (((s.Next!.Value - now).TotalSeconds % interval) + interval) % interval)
            .Order().ToArray();
        if (phases.Length == 0)
        {
            return now;
        }

        var spacing = Math.Min(stagger, (double)interval / (phases.Length + 1));
        var best = 0d;
        var largest = 0d;
        const int halves = 2;
        for (var i = 0; i < phases.Length; i++)
        {
            var end = i + 1 < phases.Length ? phases[i + 1] : phases[0] + interval;
            var gap = end - phases[i];
            if (gap > largest)
            {
                largest = gap;
                best = (phases[i] + Math.Min(spacing, gap / halves)) % interval;
            }
        }

        return now.AddSeconds(best);
    }

    /// <summary>
    /// Simulates creation, an edit or ordered resumes without publishing changes.
    /// </summary>
    /// <param name="snapshot">
    /// Registry view at the time of the request.
    /// </param>
    /// <param name="limits">
    /// Worker and spacing settings.
    /// </param>
    /// <param name="ids">
    /// Resume order, one edited job, or no identifiers for a new job.
    /// </param>
    /// <param name="draft">
    /// Proposed definition for creation or editing.
    /// </param>
    public static CapacityPreview Estimate(Snapshot snapshot, Limits limits,
        IReadOnlyList<JobId> ids, JobSpec? draft)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(ids);
        if (draft == null ? ids.Count == 0 : ids.Count > 1)
        {
            throw new InvalidFieldException("ids", "Choose jobs to resume or one draft.");
        }

        var jobs = snapshot.Jobs.ToDictionary(j => j.Job.Id);
        var selected = new HashSet<JobId>();
        if (ids.Count == 0 && draft != null)
        {
            var created = Definition.Schedule(null, draft with { Enabled = true },
                snapshot.Now, jobs.Values, limits.StaggerSeconds);
            jobs.Add(created.Id, new Job(created, snapshot.Now, created.InitialDue).State);
            _ = selected.Add(created.Id);
        }

        foreach (var id in ids)
        {
            if (!jobs.TryGetValue(id, out var current) || !selected.Add(id) ||
                (draft == null && current.Job.Spec.Enabled))
            {
                throw new RejectedException(RejectionCode.Conflict);
            }

            var spec = (draft ?? current.Job.Spec) with { Enabled = true };
            var updated = Definition.Schedule(current, spec, snapshot.Now,
                jobs.Values, limits.StaggerSeconds);
            jobs[id] = current with { Next = updated.InitialDue ?? current.Next, Job = updated };
        }

        var free = Math.Max(0, limits.Workers - snapshot.Jobs.Count(j => j.Active != null));
        var starts = selected.Select(id => jobs[id].Next!.Value).Order().ToArray();
        var ticks = new HashSet<DateTimeOffset>();
        foreach (var id in selected)
        {
            var job = jobs[id];
            var due = job.Next!.Value;
            for (var index = 0; index < HORIZON; index++)
            {
                var seconds = Math.Ceiling((due - snapshot.Heartbeat).TotalSeconds);
                _ = ticks.Add(snapshot.Heartbeat.AddSeconds(seconds));
                due = due.AddSeconds(job.Job.Spec.Interval.Seconds);
            }
        }

        var peak = ticks.Max(tick => jobs.Values.Count(j => DueAt(j, tick, snapshot)));
        return new(limits.Workers, free, limits.StaggerSeconds, peak, [.. starts])
        {
            Window = draft == null ? null : snapshot.NextWindow(draft.Portal)
        };
    }

    private static bool DueAt(JobView job, DateTimeOffset tick, Snapshot snapshot)
    {
        if (job.Next is not { } next || next > tick)
        {
            return false;
        }

        var interval = TimeSpan.FromSeconds(job.Job.Spec.Interval.Seconds);
        var due = next.AddTicks((tick - next).Ticks / interval.Ticks * interval.Ticks);
        return tick - due < TimeSpan.FromSeconds(1) &&
            !snapshot.Suppressed(job.Job.Spec.Portal, due) && !snapshot.Suppressed(job.Job.Spec.Portal, tick);
    }

    private const int HORIZON = 3;
}
