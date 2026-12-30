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
public sealed class PublicDashboard(IPortalSettings settings, IRegistry registry,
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
            var policy = settings.Publication;
            if (!policy.Enabled)
            {
                return null;
            }

            var snapshot = registry.Read();
            var jobs = Visible(snapshot, policy);
            var now = clock.GetUtcNow();
            // The same policy can only lose jobs through deletion. IDs are never reused.
            if (ReferenceEquals(policy, _policy) && _cached != null && jobs.Length == _cached.Jobs.Length &&
                now - _cached.AsOf < _lifetime && now >= _cached.AsOf)
            {
                return ReferenceEquals(policy, settings.Publication) ? _cached : null;
            }

            var report = await BuildAsync(snapshot, policy, jobs, token);
            if (!ReferenceEquals(policy, settings.Publication) ||
                jobs.Length != Visible(registry.Read(), policy).Length)
            {
                return null;
            }

            _cached = report;
            _policy = policy;
            return report;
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
        if (jobs.Length == 0)
        {
            return new(snapshot.Now, []);
        }

        var status = history.Status;
        var report = await archive.UptimeAsync(snapshot.Now, status.Policy.Cutoff(snapshot.Now),
            [.. jobs.Select(job => job.Job.Id)], token);
        var buckets = report.Buckets.ToLookup(bucket => bucket.Job);
        var labels = policy.Jobs.ToDictionary(j => j.Job);
        return new(snapshot.Now, [.. jobs
            .Select(job => Project(labels[job.Job.Id], job, snapshot, report, buckets[job.Job.Id], status.WriterHealthy))
            .OrderBy(job => job.Portal.Value, StringComparer.Ordinal)
            .ThenBy(job => job.Name.Value, StringComparer.Ordinal)]);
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

        return new(label.Name, label.Portal, health.State, total, [.. chart]);
    }

    /// <inheritdoc/>
    public void Dispose() => _refresh.Dispose();

    private static readonly TimeSpan _lifetime = TimeSpan.FromSeconds(15);
    private readonly SemaphoreSlim _refresh = new(1, 1);
    private DashboardPublication? _policy;
    private PublishedDashboard? _cached;
}
