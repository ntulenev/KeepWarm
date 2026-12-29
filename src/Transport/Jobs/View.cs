using KeepWarm.Models;

namespace KeepWarm.Transport;

/// <summary>
/// Maps domain snapshots to explicit JSON fields.
/// </summary>
public static class View
{
    /// <summary>
    /// Maps a confirmation challenge without sending payload or query values.
    /// </summary>
    /// <param name="error">
    /// Pending approval.
    /// </param>
    /// <returns>
    /// Confirmation fields for both transports.
    /// </returns>
    public static object Confirmation(ConfirmationException error)
    {
        ArgumentNullException.ThrowIfNull(error);
        var spec = error.Spec;
        return new
        {
            token = error.Challenge,
            error.Action,
            portal = spec.Portal.Value,
            name = spec.Name.Value,
            method = spec.Payload.Method,
            url = spec.Target.Safe,
            description = spec.Description.Value,
            intervalSeconds = spec.Interval.Seconds,
            typed = error.Action != "remove" && spec.Payload.Method == "DELETE"
        };
    }

    /// <summary>
    /// Returns exact editable fields for one job.
    /// </summary>
    /// <param name="view">
    /// Current job.
    /// </param>
    /// <returns>
    /// Editable definition with revision.
    /// </returns>
    public static object Edit(JobView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        var job = view.Job;
        var spec = job.Spec;
        return new
        {
            id = job.Id.Value,
            revision = job.Revision.Value,
            portal = spec.Portal.Value,
            name = spec.Name.Value,
            description = spec.Description.Value,
            spec.Payload.Method,
            spec.Payload.Body,
            spec.Payload.ContentType,
            url = spec.Target.Address.OriginalString,
            intervalSeconds = spec.Interval.Seconds,
            timeoutSeconds = spec.Timeout.Seconds,
            spec.Enabled,
            view.Next
        };
    }

    /// <summary>
    /// Maps a redacted attempt or skip.
    /// </summary>
    /// <param name="run">
    /// Historical or active event.
    /// </param>
    /// <returns>
    /// Safe display data.
    /// </returns>
    /// <param name="removed">
    /// Whether the original schedule has been removed.
    /// </param>
    public static object? Event(Run? run, bool removed = false) => run == null ? null : new
    {
        id = run.Id.Value,
        jobId = run.JobId.Value,
        revision = run.Revision.Value,
        removed,
        portal = run.Portal.Value,
        run.Name,
        run.Description,
        run.Method,
        run.Url,
        timeoutSeconds = run.Timeout,
        trigger = run.Due == null ? "manual" : "scheduled",
        run.Due,
        run.Start,
        run.Finish,
        run.Outcome,
        run.Recovery,
        code = run.Result?.Code,
        durationMs = run.Result?.DurationMs,
        error = run.Skip ?? run.Result?.Error,
        run.Time,
        type = run.Skip == null ? "attempt" : "skip"
    };

    /// <summary>
    /// Projects a safe job summary.
    /// </summary>
    /// <param name="view">
    /// Current job and health.
    /// </param>
    /// <returns>
    /// Dashboard row.
    /// </returns>
    public static object Job(JobView view) => Row(view, []);

    private static object Row(JobView view, IEnumerable<Run> events)
    {
        ArgumentNullException.ThrowIfNull(view);
        var job = view.Job;
        var spec = job.Spec;
        return new
        {
            id = job.Id.Value,
            revision = job.Revision.Value,
            portal = spec.Portal.Value,
            name = spec.Name.Value,
            description = spec.Description.Value,
            spec.Payload.Method,
            url = spec.Target.Safe,
            intervalSeconds = spec.Interval.Seconds,
            timeoutSeconds = spec.Timeout.Seconds,
            marks = events.Take(MARKS).Select(r => Event(r)),
            spec.Enabled,
            view.Next,
            active = Event(view.Active),
            latest = Event(view.Latest),
            view.Success,
            view.Failure,
            view.Streak
        };
    }

    /// <summary>
    /// Builds a point-in-time operational view and aligned UTC buckets.
    /// </summary>
    /// <param name="snapshot">
    /// State at cutoff.
    /// </param>
    /// <param name="filter">
    /// Requested range.
    /// </param>
    /// <param name="report">
    /// Retained aggregates.
    /// </param>
    /// <param name="status">
    /// Persistence diagnostics.
    /// </param>
    /// <returns>
    /// Dashboard data.
    /// </returns>
    public static object Dashboard(Snapshot snapshot, HistoryFilter filter, Report report,
        HistoryStatus status)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(status);
        var period = filter.Period;
        var jobs = snapshot.Jobs.Where(j => (filter.Job == null || j.Job.Id == filter.Job)
            && (filter.Portal == null || j.Job.Spec.Portal == filter.Portal)).ToArray();
        var byJob = report.Marks.ToLookup(r => r.JobId);
        var byBucket = report.Buckets.ToDictionary(b => b.Key);
        var chart = new List<object>();
        for (var start = period.From; start < period.To;)
        {
            var key = (long)Math.Floor((start - DateTimeOffset.UnixEpoch) / period.Step);
            var boundary = (key + 1) * period.Step.Ticks;
            var end = boundary >= (period.To - DateTimeOffset.UnixEpoch).Ticks
                ? period.To : DateTimeOffset.UnixEpoch.AddTicks(boundary);

            var stats = byBucket.GetValueOrDefault(key) ?? new Bucket(key, 0, 0, 0);
            chart.Add(new { start, end, stats.Success, stats.Failed, stats.Skipped });
            start = end;
        }
        var totals = report.Totals;
        var cutoff = status.Policy.Cutoff(snapshot.Now);
        var coverage = status.Policy.Coverage > cutoff ? status.Policy.Coverage : cutoff;
        return new
        {
            snapshot.Instance,
            snapshot.Started,
            snapshot.Now,
            snapshot.Heartbeat,
            period.From,
            period.To,
            coverage,
            partial = coverage > period.From || status.Dropped > 0 || status.WriteFailed,
            history = new
            {
                status.Policy.Days,
                cutoff,
                status.Pending,
                status.LagSeconds,
                status.Dropped,
                status.WriteFailed,
                status.CleanupFailed,
                status.LastCleanup,
                status.Deleted
            },
            report.Oldest,
            totals = new
            {
                report.Manual,
                report.Scheduled,
                totals.Success,
                totals.Failed,
                totals.Skipped,
                totals.Cancelled,
                totals.Rate,
                totals.Average,
                totals.P95,
                running = jobs.Count(j => j.Active != null)
            },
            chart,
            portals = snapshot.Jobs.GroupBy(j => j.Job.Spec.Portal).OrderBy(g => g.Key.Value, StringComparer.Ordinal)
                .Select(g => new
                {
                    name = g.Key.Value,
                    jobs = g.Count(),
                    enabled = g.Count(j => j.Job.Spec.Enabled),
                    failing = g.Count(j => j.Streak > 0),
                    maintenance = snapshot.Windows.Where(w => w.Portal == g.Key && w.Ends > snapshot.Now)
                        .Select(w => new { w.Starts, w.Ends, active = w.Includes(snapshot.Now) }).FirstOrDefault()
                }),
            jobs = jobs.Select(j => Row(status.Pending == 0 &&
                report.Streaks?.TryGetValue(j.Job.Id, out var retained) == true
                    ? j with { Streak = retained } : j, byJob[j.Job.Id])),
            filters = report.Marks.DistinctBy(r => r.JobId)
                .Select(r => new { id = r.JobId.Value, r.Name })
        };
    }

    /// <summary>
    /// Projects only non-sensitive configuration change metadata.
    /// </summary>
    /// <param name="changes">
    /// Newest first.
    /// </param>
    /// <returns>
    /// Change log page.
    /// </returns>
    public static object Changes(IReadOnlyList<AuditEntry> changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        return new
        {
            items = changes.Select(c => new
            {
                c.Sequence,
                c.Changed,
                c.Actor,
                c.Action,
                jobId = c.JobId.Value,
                c.Revision
            }),
            before = changes.Count == HistoryFilter.LIMIT ? changes[^1].Sequence : (long?)null
        };
    }

    private const int MARKS = 20;
}
