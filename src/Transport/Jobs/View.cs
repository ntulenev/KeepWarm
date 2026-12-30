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
            token = error.Challenge.Reveal(),
            action = error.Action.Value,
            portal = spec.Portal.Value,
            name = spec.Name.Value,
            method = spec.Payload.Method.Value,
            url = spec.Target.Safe,
            description = spec.Description.Value,
            intervalSeconds = spec.Interval.Seconds,
            typed = ConfirmationRequirement.For(error.Action, spec).Name != null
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
            method = spec.Payload.Method.Value,
            spec.Payload.Body,
            spec.Payload.ContentType,
            expectedCode = spec.Checks.ExpectedCode?.Value,
            spec.Checks.Contains,
            spec.Checks.JsonPath,
            spec.Checks.JsonValue,
            spec.Checks.SlowMs,
            spec.Checks.Retries,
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
        name = run.Name.Value,
        description = run.Description.Value,
        method = run.Method.Value,
        url = run.Url.Value,
        timeoutSeconds = run.Timeout.Seconds,
        trigger = run.Due == null ? "manual" : "scheduled",
        run.Due,
        run.Start,
        run.Finish,
        outcome = run.Outcome.Value,
        run.Recovery,
        code = run.Result?.Code?.Value,
        durationMs = run.Result?.DurationMs,
        retries = run.Result?.Retries,
        error = run.Skip?.Value ?? run.Result?.Error?.Value,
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
            method = spec.Payload.Method.Value,
            url = spec.Target.Safe,
            intervalSeconds = spec.Interval.Seconds,
            timeoutSeconds = spec.Timeout.Seconds,
            healthSince = job.HealthSince.Value,
            marks = events.Where(r => r.Revision.Value >= job.HealthSince.Value)
                .Take(JobActivity.LIMIT).Select(r => Event(r)),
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
        var totals = report.Summary.Statistics;
        var counts = new
        {
            report.Summary.Manual,
            report.Summary.Scheduled,
            totals.Success,
            totals.Failed,
            totals.Skipped,
            totals.Cancelled,
            totals.Rate,
            totals.Average,
            totals.P95,
            running = filter.VisibleJobs(snapshot).Count(j => j.Active != null)
        };
        return Frame(snapshot, filter, status, report.Activity, counts, report.Oldest, chart,
            schedule: report.Summary.Schedule);
    }

    /// <summary>
    /// Renders just the job catalogue and its recent activity.
    /// </summary>
    /// <param name="snapshot">
    /// Current server state.
    /// </param>
    /// <param name="filter">
    /// Selected range and jobs.
    /// </param>
    /// <param name="activity">
    /// Recent marks and retained streaks.
    /// </param>
    /// <param name="status">
    /// History diagnostics.
    /// </param>
    /// <returns>
    /// Job list and common navigation context.
    /// </returns>
    public static object Catalogue(Snapshot snapshot, HistoryFilter filter, JobActivity activity, HistoryStatus status)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(activity);
        return Frame(snapshot, filter, status, activity);
    }

    /// <summary>
    /// Supplies navigation and range counts for a run history page.
    /// </summary>
    /// <param name="snapshot">
    /// Current server state.
    /// </param>
    /// <param name="filter">
    /// Selected events.
    /// </param>
    /// <param name="page">
    /// Counts and events from a single read.
    /// </param>
    /// <param name="status">
    /// History diagnostics.
    /// </param>
    /// <returns>
    /// Range information and available jobs.
    /// </returns>
    public static object History(Snapshot snapshot, HistoryFilter filter, HistoryPage page, HistoryStatus status)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        var range = filter with { Job = null };
        return Frame(snapshot, range, status, totals: new { page.Manual, page.Scheduled }, oldest: page.Oldest,
            choices: page.Choices);
    }

    /// <summary>
    /// Maps live health separately from measurements for the selected time range.
    /// </summary>
    /// <param name="snapshot">
    /// Current jobs and maintenance windows.
    /// </param>
    /// <param name="filter">
    /// Selected time range and job scope.
    /// </param>
    /// <param name="activity">
    /// Current scheduled results from the retained history.
    /// </param>
    /// <param name="status">
    /// Writer and retention diagnostics.
    /// </param>
    /// <param name="schedule">
    /// Eligible window totals, omitted on the catalogue.
    /// </param>
    public static object Warming(Snapshot snapshot, HistoryFilter filter, JobActivity activity,
        HistoryStatus status, ScheduleTotals? schedule)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(activity);
        ArgumentNullException.ThrowIfNull(status);
        var jobs = filter.VisibleJobs(snapshot).Select(job =>
        {
            var health = WarmingStatus.Inspect(job, snapshot,
                activity.Schedules.GetValueOrDefault(job.Job.Id), status.WriterHealthy);
            var evidence = health.Evidence;
            return new
            {
                id = job.Job.Id.Value,
                name = job.Job.Spec.Name.Value,
                portal = job.Job.Spec.Portal.Value,
                state = health.State.Value,
                reason = health.Reason?.Value,
                health.Attention,
                job.Next,
                runId = evidence?.Id.Value,
                due = evidence?.Due,
                lastAttempt = evidence?.Attempt,
                attemptOutcome = evidence?.AttemptOutcome?.Value,
                attemptReason = evidence?.AttemptReason?.Value,
                lastSuccess = evidence?.Success,
                missed = evidence?.Missed ?? 0,
                risk = Risk(job.Job, activity.Risks.GetValueOrDefault(job.Job.Id), snapshot.Now)
            };
        }).ToArray();

        var completeness = status.Coverage(snapshot.Now, filter.Period.From, filter.Period.To);
        return new
        {
            snapshot.Now,
            filter.Period.From,
            filter.Period.To,
            completeness = CoverageResponse.From(completeness),
            completeness.Partial,
            slots = schedule == null ? null : new
            {
                schedule.Eligible,
                schedule.Attempted,
                schedule.Succeeded,
                schedule.Missed,
                schedule.SuccessRate,
                schedule.ExecutionRate
            },
            jobs,
            portals = jobs.GroupBy(j => j.portal).OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => new { name = g.Key, attention = g.Count(j => j.Attention) })
        };
    }

    private static object? Risk(Definition job, RiskEvidence? evidence, DateTimeOffset now)
    {
        if (evidence == null || evidence.Since != job.HealthSince)
        {
            return null;
        }
        var certificate = evidence.CertificateAt(now);
        var trend = evidence.Latency;
        return new
        {
            active = job.Spec.Enabled,
            https = job.Spec.Target.Address.Scheme == Uri.UriSchemeHttps,
            certificate = certificate == null ? null : new
            {
                evidence.Observed,
                evidence.Expires,
                certificate.Days,
                certificate.Expired,
                certificate.Critical,
                certificate.Warning
            },
            trend.LatestMs,
            trend.BaselineMs,
            trend.SlowCount,
            trend.Degraded,
            trend.PossibleColdStart
        };
    }

    private static object Frame(Snapshot snapshot, HistoryFilter filter, HistoryStatus status,
        JobActivity? activity = null, object? totals = null, DateTimeOffset? oldest = null,
        List<object>? chart = null, IReadOnlyList<HistoryChoice>? choices = null,
        ScheduleTotals? schedule = null)
    {
        ArgumentNullException.ThrowIfNull(status);
        var period = filter.Period;
        var marks = activity?.Marks ?? [];
        var byJob = marks.ToLookup(r => r.JobId);
        choices ??= [.. marks.DistinctBy(r => r.JobId)
            .Select(r => new HistoryChoice(r.JobId, r.Name, r.Portal))];
        var current = snapshot.Jobs.Select(j => j.Job.Id.Value).ToHashSet();
        var scheduler = SchedulerHealth.Inspect(snapshot);

        var cutoff = status.Policy.Cutoff(snapshot.Now);
        var completeness = status.Coverage(snapshot.Now, period.From, period.To);
        return new
        {
            instance = snapshot.Instance.Value,
            snapshot.Started,
            warming = activity == null ? null : Warming(snapshot, filter, activity, status, schedule),
            snapshot.Now,
            snapshot.Heartbeat,
            scheduler = new
            {
                scheduler.Responsive,
                scheduler.Active,
                scheduler.Overdue,
                scheduler.Stalled,
                scheduler.Missed,
                scheduler.PeakDelayMs
            },
            period.From,
            period.To,
            coverage = completeness.Start,
            completeness = CoverageResponse.From(completeness),
            completeness.Partial,
            history = new
            {
                days = status.Policy.Days.Value,
                cutoff,
                status.Pending,
                status.LagSeconds,
                status.Dropped,
                status.Loss.Recovering,
                status.WriteFailed,
                status.CleanupFailed,
                status.LastCleanup,
                status.Deleted
            },
            oldest,
            totals,
            chart = chart ?? [],
            emptyCalendars = snapshot.Series.Select(s => s.Portal)
                .Concat(snapshot.Windows.Where(w => w.Ends > snapshot.Now).Select(w => w.Portal))
                .Except(snapshot.Jobs.Select(j => j.Job.Spec.Portal))
                .Select(p => p.Value).Order(StringComparer.Ordinal),
            portals = snapshot.Jobs.GroupBy(j => j.Job.Spec.Portal).OrderBy(g => g.Key.Value, StringComparer.Ordinal)
                .Select(g => new
                {
                    name = g.Key.Value,
                    jobs = g.Count(),
                    enabled = g.Count(j => j.Job.Spec.Enabled),
                    failing = g.Count(j => j.Streak > 0),
                    maintenance = snapshot.NextWindow(g.Key) is { } w
                        ? new { w.Starts, w.Ends, active = w.Includes(snapshot.Now) } : null
                }),
            jobs = filter.VisibleJobs(snapshot).Select(j =>
                Row(j, byJob[j.Job.Id])),
            historyPortals = choices.Select(c => c.Portal.Value).Distinct().Order(StringComparer.Ordinal),
            filters = choices.Where(c => filter.Portal is not { } portal || c.Portal == portal)
                .DistinctBy(c => c.Id)
                .Select(c => new { id = c.Id.Value, name = c.Name.Value, removed = !current.Contains(c.Id.Value) })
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
                sequence = c.Sequence.Value,
                c.Changed,
                actor = c.Actor.Value,
                action = c.Action.Value,
                jobId = c.JobId?.Value,
                c.Detail,
                revision = c.Revision?.Value
            }),
            before = changes.Count == HistoryFilter.LIMIT ? changes[^1].Sequence.Value : (long?)null
        };
    }
}
