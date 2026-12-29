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
            name = spec.Name.Value,
            description = spec.Description.Value,
            spec.Payload.Method,
            spec.Payload.Body,
            spec.Payload.ContentType,
            url = spec.Target.Address.OriginalString,
            intervalSeconds = spec.Interval.Seconds,
            timeoutSeconds = spec.Timeout.Seconds,
            spec.Enabled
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
    /// <param name="window">
    /// Requested duration.
    /// </param>
    /// <param name="jobId">
    /// Optional job filter.
    /// </param>
    /// <returns>
    /// Dashboard data.
    /// </returns>
    public static object Dashboard(Snapshot snapshot, string? window = null, Guid? jobId = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var period = Period.Select(window, snapshot.Now);
        var jobs = snapshot.Jobs.Where(j => jobId == null ||
            j.Job.Id.Value == jobId).ToArray();
        var events = snapshot.Runs.Where(period.Includes)
            .Where(r => jobId == null || r.JobId.Value == jobId).ToArray();
        var byJob = events.Reverse().ToLookup(r => r.JobId);
        var byBucket = events.ToLookup(r => r.Time.UtcTicks / period.Step.Ticks);
        var chart = new List<object>();
        for (var start = period.From; start < period.To;)
        {
            var key = start.UtcTicks / period.Step.Ticks;
            var end = new DateTimeOffset((key + 1) * period.Step.Ticks, TimeSpan.Zero);
            if (end > period.To)
            {
                end = period.To;
            }

            var stats = Statistics.Measure(byBucket[key]);
            chart.Add(new { start, end, stats.Success, stats.Failed, stats.Skipped });
            start = end;
        }
        var totals = Statistics.Measure(events);
        return new
        {
            snapshot.Instance,
            snapshot.Started,
            snapshot.Now,
            snapshot.Heartbeat,
            period.From,
            period.To,
            snapshot.Coverage,
            partial = snapshot.Coverage > period.From,
            oldest = snapshot.Runs.FirstOrDefault()?.Time,
            totals = new
            {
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
            jobs = jobs.Select(j => Row(j, byJob[j.Job.Id])),
            filters = snapshot.Runs.Reverse().DistinctBy(r => r.JobId)
                .Select(r => new { id = r.JobId.Value, r.Name })
        };
    }

    private const int MARKS = 20;
}
