using System.Collections.Immutable;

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
    public History(IRegistry registry, IArchive archive, TimeProvider clock)
    {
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
                return new(_policy, _registry.Pending + _inFlight, _registry.Loss,
                    _failed, _cleaned, _deleted, _cleanupFailed,
                    _oldest is { } time ? Math.Max(0, (_clock.GetUtcNow() - time).TotalSeconds) : 0);
            }
        }
    }

    /// <inheritdoc/>
    public async Task InitializeAsync(CancellationToken token)
    {
        _policy = await _archive.PolicyAsync(token);
        _registry.Configure(_policy);
        var cutoff = _policy.Cutoff(_clock.GetUtcNow());
        _saved = await _archive.LossAsync(cutoff, token);
        _registry.ConfirmLoss(HistoryLoss.Empty, _saved);
        _drainedAt = _saved.Count;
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
        const int batchSize = 128;
        var batch = new List<Run>(batchSize);
        try
        {
            while (true)
            {
                if (batch.Count == 0)
                {
                    batch.Add(await _registry.DequeueAsync(token));
                }

                Fill(batch, batchSize);
                try
                { await CommitAsync(batch, token); }
                catch (Exception) when (!token.IsCancellationRequested)
                {
                    lock (_gate)
                    {
                        _failed = true;
                    }

                    await Task.Delay(_retry, _clock, token);
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            using var grace = new CancellationTokenSource(_shutdown, _clock);
            while (!grace.IsCancellationRequested)
            {
                Fill(batch, batchSize);
                if (batch.Count == 0)
                {
                    break;
                }

                try
                {
                    await CommitAsync(batch, grace.Token);
                }
                catch (Exception)
                {
                    lock (_gate)
                    {
                        _failed = true;
                    }

                    if (!grace.IsCancellationRequested)
                    {
                        try
                        {
                            await Task.Delay(_retry, _clock, grace.Token);
                        }
                        catch (OperationCanceledException) when (grace.IsCancellationRequested)
                        {
                            break;
                        }
                    }
                }
            }
        }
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
            if (_policy.Days != expected)
            {
                throw new RejectedException(RejectionCode.Stale);
            }

            if (days.Value < expected.Value && !confirmed)
            {
                throw new RejectedException(RejectionCode.ConfirmRetention);
            }

            _policy = await _archive.ChangeAsync(days, expected, _policy.Boundary(days, _clock.GetUtcNow()), actor, token);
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

    private void Fill(List<Run> batch, int size)
    {
        while (batch.Count < size && _registry.TryDequeue(out var next))
        {
            batch.Add(next!);
        }

        lock (_gate)
        {
            _inFlight = batch.Count;
            _oldest = batch.Count == 0 ? null : batch.Min(r => r.Time);
        }
    }

    private async Task CommitAsync(List<Run> batch, CancellationToken token)
    {
        var cutoff = _policy.Cutoff(_clock.GetUtcNow());
        _ = batch.RemoveAll(r => r.Time < cutoff);
        if (batch.Count != 0)
        {
            await _archive.AppendAsync(batch, token);
        }

        var loss = _registry.Loss;
        if (loss.Recovering)
        {
            var empty = _registry.Pending == 0;
            var recovered = empty && batch.Count != 0 && _drainedAt == loss.Count;
            if (recovered || loss.Count != _saved.Count)
            {
                var checkpoint = new HistoryLoss(loss.Count, !recovered,
                    [.. loss.Gaps.Where(gap => gap.Last >= cutoff)]);
                await _archive.SaveLossAsync(checkpoint, token);
                _registry.ConfirmLoss(loss, checkpoint);
                _saved = checkpoint;
            }

            if (empty)
            {
                _drainedAt = loss.Count;
            }
        }

        batch.Clear();
        lock (_gate)
        {
            _inFlight = 0;
            _oldest = null;
            _failed = false;
        }
    }

    private static readonly TimeSpan _probe = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan _retry = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan _shutdown = TimeSpan.FromSeconds(10);
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly SemaphoreSlim _changes = new(1, 1);
    private readonly Lock _gate = new();
    private readonly IRegistry _registry;
    private readonly IArchive _archive;
    private readonly TimeProvider _clock;
    private volatile Retention _policy = new(new(Retention.WEEK), DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);
    private DateTimeOffset? _oldest;
    private int _disposed;
    private int _inFlight;
    private long _drainedAt;
    private HistoryLoss _saved = HistoryLoss.Empty;
    private bool _failed;
    private bool _cleanupFailed;
    private long _deleted;
    private DateTimeOffset? _cleaned;
}
