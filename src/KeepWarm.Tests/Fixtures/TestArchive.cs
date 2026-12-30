using System.Collections.Immutable;

using KeepWarm.Abstractions.Application;
using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;

namespace KeepWarm.Tests;

internal sealed class TestArchive(IRegistry registry) : ITestArchive, IMonitoringReader
{
    public MonitoringLog? Current { get; set; }

    public Task<Retention> PolicyAsync(CancellationToken token) => Task.FromResult(_policy);

    public Task<Retention> ChangeAsync(RetentionDays days, RetentionDays expected, DateTimeOffset boundary,
        AuditActor actor, CancellationToken token) => Task.FromResult(_policy = new Retention(days, _policy.Coverage, boundary));

    public Task<long> CountAsync(DateTimeOffset before, CancellationToken token) =>
        Task.FromResult(Retained.LongCount(run => run.Time < before));

    public ImmutableArray<Run> Retained { get; set; } = [];

    public HistoryLoss Loss { get; set; } = HistoryLoss.Empty;

    public Task<HistoryLoss> LossAsync(DateTimeOffset cutoff, CancellationToken token) =>
        Task.FromResult(Loss);

    public Task SaveLossAsync(HistoryLoss loss, CancellationToken token)
    {
        Loss = loss;
        return Task.CompletedTask;
    }

    public bool Offline { get; set; }
    public List<RunId> Writes { get; } = [];

    public Task AppendAsync(IReadOnlyList<Run> batch, CancellationToken token)
    {
        if (Offline)
        {
            throw new IOException();
        }

        Writes.AddRange(batch.Select(r => r.Id));
        return Task.CompletedTask;
    }

    public Task<long> PurgeAsync(DateTimeOffset before, CancellationToken token) =>
        Offline ? throw new IOException() : Task.FromResult(0L);

    public Task<ImmutableArray<Run>> PageAsync(HistoryFilter filter, CancellationToken token) =>
        Task.FromResult(Select(filter).ToImmutableArray());

    public Task<IReadOnlyDictionary<PortalName, Statistics>> PortalsAsync(HistoryFilter filter,
        CancellationToken token) => Task.FromResult<IReadOnlyDictionary<PortalName, Statistics>>(
            Select(filter).GroupBy(r => r.Portal).ToDictionary(g => g.Key, Statistics.Measure));

    public Task<Timeline> TimelineAsync(HistoryFilter filter, CancellationToken token) =>
        Task.FromResult(new Timeline(0, 0, 0, []));

    public Task<IncidentSummary> IncidentsAsync(HistoryFilter filter, CancellationToken token)
    {
        var rows = Select(filter).ToArray();
        var failed = rows.Where(r => r.Outcome.Value == "failure").ToArray();
        return Task.FromResult(new IncidentSummary(failed.Select(r => r.JobId).Distinct().Count(),
            failed.Length, rows.Count(r => r.Recovery), 0, 0, 0, failed.FirstOrDefault()?.Time));
    }

    public Task<RunTotals> TotalsAsync(HistoryFilter filter, CancellationToken token)
    {
        var rows = Select(filter).ToArray();
        return Task.FromResult(Totals(rows));
    }

    private static RunTotals Totals(IReadOnlyCollection<Run> rows)
    {
        var scheduled = rows.Count(r => r.Due != null && r.Skip == null);
        return new(Statistics.Measure(rows), rows.Count(r => r.Due == null),
            new(scheduled, rows.Count(r => r.Due != null && r.Outcome.Value == "success"),
                rows.Count(r => r.Skip?.Value is "busy" or "capacity" or "delayed")));
    }

    public Task<JobActivity> ActivityAsync(HistoryFilter filter,
        IReadOnlyList<JobId> jobs, CancellationToken token, DateTimeOffset? cutoff = null) =>
        Task.FromResult(new JobActivity([.. Select(filter).Where(r => jobs.Contains(r.JobId))]));

    public Task<HistoryPage> BrowseAsync(HistoryFilter filter, DateTimeOffset cutoff, CancellationToken token)
    {
        var retained = Runs().Where(filter.Period.Includes).ToArray();
        var choices = retained.OrderByDescending(r => r.Time).ThenByDescending(r => r.Id.Value)
            .DistinctBy(r => (r.JobId, r.Portal))
            .Select(r => new HistoryChoice(r.JobId, r.Name, r.Portal));
        var rows = retained.Where(r => filter.Portal == null || r.Portal == filter.Portal).ToArray();
        return Task.FromResult(new HistoryPage([.. Select(filter)],
            rows.Count(r => r.Due == null), rows.Count(r => r.Due != null && r.Skip == null),
            Runs().FirstOrDefault(r => r.Time >= cutoff)?.Time, [.. choices]));
    }

    public Task<Report> MeasureAsync(HistoryFilter filter, DateTimeOffset cutoff,
        IReadOnlyList<JobId> jobs, CancellationToken token)
    {
        var rows = Select(filter).ToImmutableArray();
        var summary = Totals(rows);
        return Task.FromResult(new Report(summary, rows.LastOrDefault()?.Time, [],
            new(rows)));
    }

    public Task<ImmutableArray<Health>> RestoreAsync(DateTimeOffset cutoff, CancellationToken token) =>
        Task.FromResult(ImmutableArray<Health>.Empty);

    private IEnumerable<Run> Runs() => registry.Read().Runs.Concat(Retained)
        .OrderBy(r => r.Time).ThenBy(r => r.Id.Value);

    private IEnumerable<Run> Select(HistoryFilter f) => Runs().Reverse()
        .Where(f.Period.Includes).Where(r => f.Job == null || r.JobId == f.Job)
        .Where(r => f.MinRevision == null || r.Revision.Value >= f.MinRevision.Value.Value)
        .Where(r => f.Run == null || r.Id == f.Run)
        .Where(r => f.Outcome == null || r.Outcome == f.Outcome)
        .Where(r => f.Portal == null || r.Portal == f.Portal)
        .Where(r => f.Code == null || r.Result?.Code == f.Code)
        .Where(r => f.Trigger == null || f.Trigger.Value == "manual" == (r.Due == null))
        .Where(r => f.Before == null || r.Time < f.Before ||
            (r.Time == f.Before && r.Id.Value.CompareTo(f.Tie!.Value.Value) < 0));

    public Task<ImmutableArray<MaintenanceSeries>> SeriesAsync(CancellationToken token) =>
        Task.FromResult(ImmutableArray<MaintenanceSeries>.Empty);

    public Task SaveSeriesAsync(MaintenanceSeries series, AuditActor actor, CancellationToken token) =>
        Task.CompletedTask;

    public Task<ImmutableArray<Maintenance>> WindowsAsync(CancellationToken token) =>
        Task.FromResult(ImmutableArray<Maintenance>.Empty);

    public Task WindowAsync(PortalName portal, Maintenance? window, AuditActor actor, CancellationToken token) =>
        Task.CompletedTask;

    public async Task<UptimeReport> UptimeAsync(DateTimeOffset until, DateTimeOffset cutoff,
        IReadOnlyList<JobId> jobs, CancellationToken token)
    {
        Requested = [.. jobs];
        await ReadAllowed.WaitAsync(token);
        return new UptimeReport([], Buckets);
    }

    internal Task ReadAllowed { get; set; } = Task.CompletedTask;
    internal ImmutableArray<JobId> Requested { get; private set; } = [];

    public ImmutableArray<UptimeBucket> Buckets { get; set; } = [];

    public Task<DashboardPublication> PublicationAsync(CancellationToken token) => Task.FromResult(Published);

    public Task PublishAsync(DashboardPublication publication, AuditActor actor, CancellationToken token)
    {
        Published = publication;
        return Task.CompletedTask;
    }

    private DashboardPublication Published { get; set; } = DashboardPublication.Private;

    public Task<AlertRule> AlertsAsync(CancellationToken token) =>
        Task.FromResult(_alerts);

    public Task AlertsAsync(AlertPreferences preferences, AuditActor actor, CancellationToken token)
    {
        _alerts = new(preferences.Enabled, preferences.Threshold, 0, 0,
            preferences.Daily ?? _alerts.Daily, preferences.Weekly ?? _alerts.Weekly,
            preferences.Missed ?? _alerts.Missed, preferences.Resumed ?? _alerts.Resumed,
            preferences.Certificates ?? _alerts.Certificates);
        return Task.CompletedTask;
    }

    public Task<Notice?> ClaimAsync(IReadOnlyList<PortalName> blocked, CancellationToken token) => Task.FromResult<Notice?>(null);

    public Task AcknowledgeAsync(RunId id, bool success, CancellationToken token) => Task.CompletedTask;

    public Task<bool> ReserveAsync(DigestCadence cadence, DateTimeOffset until, CancellationToken token) =>
        Task.FromResult(false);

    public Task RecordAsync(DigestCadence cadence, DateTimeOffset until, bool success, CancellationToken token) =>
        Task.CompletedTask;

    public Task ProbeAsync(CancellationToken token) => Task.CompletedTask;

    public Task<RiskPolicy> RisksAsync(CancellationToken token) => Task.FromResult(_risk);

    public Task SaveRisksAsync(RiskPolicy policy, AuditActor actor, CancellationToken token)
    {
        if (policy.Revision != Revision.Next(_risk.Revision))
        {
            throw new RejectedException(RejectionCode.Stale);
        }
        _risk = policy;
        return Task.CompletedTask;
    }

    private RiskPolicy _risk = new(new(1), 30, 7, 3);
    private AlertRule _alerts = new(false, new(3), 0, 0);
    private Retention _policy = new(new(7), DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);
}
