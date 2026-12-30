using System.Collections.Immutable;

using KeepWarm.Abstractions.Application;
using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;

namespace KeepWarm.Logic;

/// <summary>
/// Keeps metric I/O and cleanup off the scheduler lock.
/// </summary>
public sealed class History : IHistoryBackend, IDisposable
{
    /// <summary>
    /// Connects the live event buffer to durable storage.
    /// </summary>
    /// <param name="registry">
    /// Scheduler state.
    /// </param>
    /// <param name="archive">
    /// Metrics storage.
    /// </param>
    /// <param name="clock">
    /// Shared server clock.
    /// </param>
    /// <param name="monitoring">
    /// Last confirmed scheduler activity.
    /// </param>
    public History(IHistoryBuffer registry, IArchive archive, TimeProvider clock,
        IMonitoringReader monitoring)
        : this(registry ?? throw new ArgumentNullException(nameof(registry)),
            archive ?? throw new ArgumentNullException(nameof(archive)),
            clock ?? throw new ArgumentNullException(nameof(clock)),
            new HistoryDrain(registry, archive, clock), monitoring)
    {
    }

    /// <summary>
    /// Connects reports and retention to the single writer.
    /// </summary>
    /// <param name="registry">
    /// Retained health and current policy.
    /// </param>
    /// <param name="archive">
    /// Durable storage.
    /// </param>
    /// <param name="clock">
    /// Clock for the shared rolling window.
    /// </param>
    /// <param name="drain">
    /// Batch persistence and recovery.
    /// </param>
    /// <param name="monitoring">
    /// Last confirmed scheduler activity.
    /// </param>
    internal History(IHistoryBuffer registry, IArchive archive, TimeProvider clock,
        IHistoryDrain drain, IMonitoringReader monitoring)
    {
        _monitoring = monitoring ?? throw new ArgumentNullException(nameof(monitoring));
        _drain = drain;
        _registry = registry;
        _archive = archive;
        _clock = clock;
    }

    /// <inheritdoc/>
    public HistoryStatus Status
    {
        get
        {
            lock (_gate)
            {
                return _drain.Inspect(_policy, _cleaned, _deleted, _cleanupFailed) with
                {
                    Monitoring = _monitoring.Current
                };
            }
        }
    }

    /// <inheritdoc/>
    public async Task InitializeAsync(CancellationToken token)
    {
        _policy = await _archive.PolicyAsync(token);
        _registry.Configure(_policy);
        var cutoff = _policy.Cutoff(_clock.GetUtcNow());
        await _drain.RestoreAsync(cutoff, token);
        foreach (var item in await _archive.RestoreAsync(cutoff, token))
        {
            _registry.Restore(item);
        }

        _ = _ready.TrySetResult();
    }

    /// <inheritdoc/>
    public async Task DrainAsync(CancellationToken token)
    {
        await _ready.Task.WaitAsync(token);
        await _drain.RunAsync(() => _policy, token);
    }

    /// <inheritdoc/>
    public async Task CleanAsync(CancellationToken token)
    {
        await _ready.Task.WaitAsync(token);
        try
        {
            var deleted = await _archive.PurgeAsync(_policy.Cutoff(_clock.GetUtcNow()), token);
            lock (_gate)
            {
                _cleaned = _clock.GetUtcNow();
                _deleted = deleted;
                _cleanupFailed = false;
            }
        }
        catch (Exception) when (!token.IsCancellationRequested)
        {
            lock (_gate)
            {
                _cleanupFailed = true;
            }
        }
    }

    /// <inheritdoc/>
    public async Task<RetentionPreview> PreviewAsync(RetentionDays days, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(days);
        var cutoff = _policy.Boundary(days, _clock.GetUtcNow());
        return new(await _archive.CountAsync(cutoff, token), cutoff);
    }

    /// <inheritdoc/>
    public async Task<Retention> SetAsync(RetentionDays days, RetentionDays expected, bool confirmed,
        AuditActor actor, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(days);
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(actor);
        await _changes.WaitAsync(token);
        try
        {
            var floor = _policy.ChangeBoundary(days, expected, confirmed, _clock.GetUtcNow());
            _policy = await _archive.ChangeAsync(days, expected, floor, actor, token);
            _registry.Configure(_policy);
            return _policy;
        }
        finally { _ = _changes.Release(); }
    }

    /// <inheritdoc/>
    public Task<ImmutableArray<Run>> PageAsync(HistoryFilter filter, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var cutoff = _policy.Cutoff(_clock.GetUtcNow());
        return _archive.PageAsync(Restrict(filter, cutoff), token);
    }

    /// <inheritdoc/>
    public Task<IReadOnlyDictionary<PortalName, Statistics>> PortalsAsync(HistoryFilter filter,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(filter);
        return _archive.PortalsAsync(Restrict(filter, _policy.Cutoff(_clock.GetUtcNow())), token);
    }

    /// <inheritdoc/>
    public Task<Timeline> TimelineAsync(HistoryFilter filter, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(filter);
        return _archive.TimelineAsync(Restrict(filter, _policy.Cutoff(_clock.GetUtcNow())), token);
    }

    /// <inheritdoc/>
    public Task<IncidentSummary> IncidentsAsync(HistoryFilter filter, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(filter);
        return _archive.IncidentsAsync(Restrict(filter, _policy.Cutoff(_clock.GetUtcNow())), token);
    }

    /// <inheritdoc/>
    public Task<RunTotals> TotalsAsync(HistoryFilter filter, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(filter);
        return _archive.TotalsAsync(Restrict(filter, _policy.Cutoff(_clock.GetUtcNow())), token);
    }

    /// <inheritdoc/>
    public Task<JobActivity> ActivityAsync(HistoryFilter filter, IReadOnlyList<JobId> jobs,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var cutoff = _policy.Cutoff(_clock.GetUtcNow());
        return _archive.ActivityAsync(Restrict(filter, cutoff), jobs, token, cutoff);
    }

    /// <inheritdoc/>
    public Task<HistoryPage> BrowseAsync(HistoryFilter filter, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var cutoff = _policy.Cutoff(_clock.GetUtcNow());
        return _archive.BrowseAsync(Restrict(filter, cutoff), cutoff, token);
    }

    /// <inheritdoc/>
    public async Task<SummaryReport> ReportAsync(Snapshot snapshot, HistoryFilter filter,
        bool comparable, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(filter);
        var visible = filter.VisibleJobs(snapshot).ToArray();
        if (comparable)
        {
            if (filter.Job == null || visible.Length != 1)
            {
                throw new InvalidFieldException("jobId", "Choose a current job.");
            }

            filter = filter with { MinRevision = visible[0].Job.HealthSince };
        }

        var cutoff = _policy.Cutoff(_clock.GetUtcNow());
        var data = await _archive.MeasureAsync(Restrict(filter, cutoff), cutoff,
            [.. visible.Select(j => j.Job.Id)], token);
        return new(filter, data, Status);
    }

    /// <inheritdoc/>
    public async Task<bool> AvailableAsync(CancellationToken token)
    {
        using var timer = new CancellationTokenSource(_probe, _clock);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token, timer.Token);
        try
        {
            await _archive.ProbeAsync(limit.Token);
            return true;
        }
        catch (Exception) when (!token.IsCancellationRequested) { return false; }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _changes.Dispose();
        }
    }

    private static HistoryFilter Restrict(HistoryFilter filter, DateTimeOffset cutoff) =>
        filter.Period.From < cutoff
            ? filter with { Period = filter.Period.RetainedFrom(cutoff) } : filter;

    private static readonly TimeSpan _probe = TimeSpan.FromSeconds(2);
    private readonly IHistoryDrain _drain;
    private readonly IMonitoringReader _monitoring;
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly SemaphoreSlim _changes = new(1, 1);
    private readonly Lock _gate = new();
    private readonly IHistoryBuffer _registry;
    private readonly IArchive _archive;
    private readonly TimeProvider _clock;
    private volatile Retention _policy = new(new(Retention.WEEK), DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);
    private int _disposed;
    private bool _cleanupFailed;
    private long _deleted;
    private DateTimeOffset? _cleaned;
}
