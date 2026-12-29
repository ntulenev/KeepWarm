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
            token = error.Challenge, error.Action, name = spec.Name.Value,
            method = spec.Payload.Method, url = spec.Target.Safe,
            description = spec.Description.Value, intervalSeconds = spec.Interval.Seconds,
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
            id = job.Id.Value, revision = job.Revision.Value, name = spec.Name.Value,
            description = spec.Description.Value, spec.Payload.Method,
            spec.Payload.Body, spec.Payload.ContentType, url = spec.Target.Address.OriginalString,
            intervalSeconds = spec.Interval.Seconds, timeoutSeconds = spec.Timeout.Seconds,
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
    public static object? Event(Run? run) => run == null ? null : new
    {
        id = run.Id.Value, jobId = run.JobId.Value, revision = run.Revision.Value,
        run.Name, run.Description, run.Method, run.Url, timeoutSeconds = run.Timeout,
        trigger = run.Due == null ? "manual" : "scheduled",
        run.Due, run.Start, run.Finish, run.Outcome, run.Recovery,
        code = run.Result?.Code, durationMs = run.Result?.DurationMs,
        error = run.Skip ?? run.Result?.Error, run.Time,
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
    public static object Job(JobView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        var job = view.Job;
        var spec = job.Spec;
        return new
        {
            id = job.Id.Value, revision = job.Revision.Value, name = spec.Name.Value,
            description = spec.Description.Value, spec.Payload.Method, url = spec.Target.Safe,
            intervalSeconds = spec.Interval.Seconds, timeoutSeconds = spec.Timeout.Seconds,
            spec.Enabled, view.Next, active = Event(view.Active), latest = Event(view.Latest),
            view.Success, view.Failure, view.Streak
        };
    }

    /// <summary>
    /// Builds a point-in-time operational view.
    /// </summary>
    /// <param name="snapshot">
    /// State at the request cutoff.
    /// </param>
    /// <returns>
    /// Dashboard data.
    /// </returns>
    public static object Dashboard(Snapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return new
        {
            snapshot.Instance, snapshot.Started, snapshot.Now, snapshot.Heartbeat,
            jobs = snapshot.Jobs.Select(Job)
        };
    }
}
