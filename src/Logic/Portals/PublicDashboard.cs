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

            var now = clock.GetUtcNow();
            if (ReferenceEquals(policy, _policy) && _cached != null &&
                now - _cached.AsOf < _lifetime && now >= _cached.AsOf)
            {
                return _cached;
            }

            var snapshot = registry.Read();
            var status = history.Status;
            var report = await archive.UptimeAsync(snapshot.Now, status.Policy.Cutoff(snapshot.Now),
                [.. snapshot.Jobs.Select(job => job.Job.Id)], token);
            if (!ReferenceEquals(policy, settings.Publication))
            {
                return null;
            }

            var buckets = report.Buckets.ToLookup(bucket => bucket.Job);
            _cached = new(snapshot.Now, [.. snapshot.Jobs
                .OrderBy(job => job.Job.Spec.Portal.Value, StringComparer.Ordinal)
                .ThenBy(job => job.Job.Spec.Name.Value, StringComparer.Ordinal)
                .Select(job => Project(job, snapshot, report, buckets[job.Job.Id], status.WriterHealthy))]);
            _policy = policy;
            return _cached;
        }
        finally
        {
            _ = _refresh.Release();
        }
    }

    private static PublishedJob Project(JobView job, Snapshot snapshot, UptimeReport report,
        IEnumerable<UptimeBucket> buckets, bool reliable)
    {
        var spec = job.Job.Spec;
        var health = WarmingStatus.Inspect(job, snapshot,
            report.Schedules.GetValueOrDefault(job.Job.Id), reliable);
        var chart = new Uptime[PublishedDashboard.HOURS];
        var total = new Uptime();
        foreach (var bucket in buckets)
        {
            total = total.Combine(bucket.Sample);
            chart[bucket.Hour] = bucket.Sample;
        }

        var name = ContainsAddress(spec.Name.Value) ? new JobName("Private job") : spec.Name;
        var portal = ContainsAddress(spec.Portal.Value) ? new PortalName("Private portal") : spec.Portal;
        return new(name, portal, new(health.State), total, [.. chart]);
    }

    private static bool ContainsAddress(string label) =>
        label.Contains("://", StringComparison.Ordinal) ||
        label.Contains("www.", StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc/>
    public void Dispose() => _refresh.Dispose();

    private static readonly TimeSpan _lifetime = TimeSpan.FromSeconds(15);
    private readonly SemaphoreSlim _refresh = new(1, 1);
    private DashboardPublication? _policy;
    private PublishedDashboard? _cached;
}
