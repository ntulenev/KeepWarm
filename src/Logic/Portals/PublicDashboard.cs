using KeepWarm.Abstractions.Application;
using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;

namespace KeepWarm.Logic;

/// <summary>
/// Shares a bounded health report across visitors of this single host.
/// </summary>
/// <param name="settings">
/// Current global publication policy.
/// </param>
/// <param name="registry">
/// Live job names and maintenance windows.
/// </param>
/// <param name="history">
/// Retention and writer health.
/// </param>
/// <param name="archive">
/// Durable scheduled checks.
/// </param>
/// <param name="clock">
/// Server clock for the shared report lifetime.
/// </param>
public sealed class PublicDashboard(IPortalSettings settings, IRegistryView registry,
    IHistory history, IArchive archive, TimeProvider clock) : IPublicDashboard, IDisposable
{
    /// <inheritdoc/>
    public async Task<PublishedDashboard?> ReadAsync(CancellationToken token)
    {
        if (!settings.Publication.Enabled)
        {
            return null;
        }

        await _refresh.WaitAsync(token);
        try
        {
            // A live edit invalidates the old projection. Rebuild once before asking
            // the client to retry. Only a genuinely private page returns no report.
            const int attempts = 2;
            for (var attempt = 0; attempt < attempts; attempt++)
            {
                var policy = settings.Publication;
                var snapshot = registry.Read();
                if (!policy.VisibleIn(snapshot))
                {
                    return null;
                }

                var jobs = Visible(snapshot, policy);
                var now = clock.GetUtcNow();
                var report = ReferenceEquals(policy, _policy) && _cached != null &&
                    Matches(snapshot, jobs) && now >= _cached.AsOf && now - _cached.AsOf < _lifetime
                    ? _cached : await BuildAsync(snapshot, policy, jobs, token);
                var current = registry.Read();
                if (ReferenceEquals(policy, settings.Publication) &&
                    SameSelection(snapshot, jobs, current, Visible(current, policy)))
                {
                    _cached = report;
                    _policy = policy;
                    _calendar = snapshot.CalendarVersion;
                    _sources = jobs.ToDictionary(j => j.Job.Id, j => j.Job.Revision);
                    return report;
                }
            }

            return settings.Publication.VisibleIn(registry.Read())
                ? throw new RejectedException(RejectionCode.Stale) : null;
        }
        finally
        {
            _ = _refresh.Release();
        }
    }

    /// <inheritdoc/>
    public Task<PublishedDashboard> PreviewAsync(DashboardPublication publication, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(publication);
        var snapshot = registry.Read();
        var jobs = Visible(snapshot, publication);
        if (jobs.Length != publication.Jobs.Length || settings.Publication.Version != publication.Version)
        {
            throw new RejectedException(RejectionCode.Stale);
        }

        return BuildAsync(snapshot, publication, jobs, token);
    }

    private static JobView[] Visible(Snapshot snapshot, DashboardPublication policy)
    {
        var selected = policy.Jobs.Select(j => j.Job).ToHashSet();
        return [.. snapshot.Jobs.Where(job => selected.Contains(job.Job.Id))];
    }

    private async Task<PublishedDashboard> BuildAsync(Snapshot snapshot, DashboardPublication policy,
        JobView[] jobs, CancellationToken token)
    {
        var status = history.Status;
        var report = await archive.UptimeAsync(snapshot.Now, status.Policy.Cutoff(snapshot.Now),
            [.. jobs.Select(job => job.Job.Id)], token);
        var buckets = report.Buckets.ToLookup(bucket => bucket.Job);
        var labels = policy.Jobs.ToDictionary(j => j.Job);
        return new(snapshot.Now, [.. jobs
            .Select(job => Project(labels[job.Job.Id], job, snapshot, report, buckets[job.Job.Id], status.WriterHealthy))
            .OrderBy(job => job.Portal.Value, StringComparer.Ordinal)
            .ThenBy(job => job.Name.Value, StringComparer.Ordinal)],
            [.. Enumerable.Range(-PublishedDashboard.HOURS, PublishedDashboard.HOURS)
                .Select(offset => Incomplete(status, snapshot.Now, offset))]);
    }

    private static bool Incomplete(HistoryStatus status, DateTimeOffset now, int offset)
    {
        var start = now.AddHours(offset);
        var coverage = status.Coverage(now, start, start.AddHours(1));
        return coverage.Limited || coverage.Missing || (offset == -1 && coverage.Delayed);
    }

    private static PublishedJob Project(PublicListing label, JobView job, Snapshot snapshot, UptimeReport report,
        IEnumerable<UptimeBucket> buckets, bool reliable)
    {
        var health = WarmingStatus.Inspect(job, snapshot,
            report.Schedules.GetValueOrDefault(job.Job.Id), reliable);
        var chart = new Uptime[PublishedDashboard.HOURS];
        var total = new Uptime();
        foreach (var bucket in buckets)
        {
            total = total.Combine(bucket.Sample);
            chart[bucket.Hour] = bucket.Sample;
        }

        var window = snapshot.NextWindow(job.Job.Spec.Portal, true);
        return new(label.Name, label.Portal, health.State, total, [.. chart])
        {
            Maintenance = window == null ? null : new(window.Starts, window.Ends)
        };
    }

    private bool Matches(Snapshot snapshot, JobView[] jobs) =>
        snapshot.CalendarVersion == _calendar && _sources.Count == jobs.Length &&
        jobs.All(j => _sources.TryGetValue(j.Job.Id, out var version) && j.Job.Revision == version);

    private static bool SameSelection(Snapshot before, JobView[] jobs, Snapshot current, JobView[] live) =>
        before.CalendarVersion == current.CalendarVersion && SameJobs(jobs, live);

    private static bool SameJobs(JobView[] prior, JobView[] current)
    {
        return prior.Length == current.Length && prior.Zip(current)
            .All(pair => pair.First.Job.Id == pair.Second.Job.Id &&
                pair.First.Job.Revision == pair.Second.Job.Revision);
    }

    /// <inheritdoc/>
    public void Dispose() => _refresh.Dispose();

    private static readonly TimeSpan _lifetime = TimeSpan.FromSeconds(15);
    private readonly SemaphoreSlim _refresh = new(1, 1);
    private DashboardPublication? _policy;
    private PublishedDashboard? _cached;
    private long _calendar;
    private Dictionary<JobId, Revision> _sources = [];
}
