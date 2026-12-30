using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;

namespace KeepWarm.Logic;

/// <summary>
/// Writes ordered batches and persists overflow recovery independently of reporting.
/// </summary>
/// <param name="registry">
/// Bounded queue and loss state.
/// </param>
/// <param name="archive">
/// Durable metrics.
/// </param>
/// <param name="clock">
/// Clock for retries, shutdown and lag.
/// </param>
internal sealed class HistoryDrain(IPendingMetrics registry, IArchive archive,
    TimeProvider clock) : IHistoryDrain
{
    /// <inheritdoc/>
    public async Task RestoreAsync(DateTimeOffset cutoff, CancellationToken token)
    {
        _saved = await archive.LossAsync(cutoff, token);
        registry.ConfirmLoss(HistoryLoss.Empty, _saved);
        _drainedAt = _saved.Count;
    }

    /// <inheritdoc/>
    public HistoryStatus Inspect(Retention policy, DateTimeOffset? cleaned, long deleted, bool cleanupFailed)
    {
        lock (_gate)
        {
            return new(policy, registry.Pending + _inFlight, registry.Loss,
                _failed, cleaned, deleted, cleanupFailed,
                _oldest is { } time ? Math.Max(0, (clock.GetUtcNow() - time).TotalSeconds) : 0);
        }
    }

    /// <inheritdoc/>
    public async Task RunAsync(Func<Retention> policy, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(policy);
        const int batchSize = 128;
        var batch = new List<Run>(batchSize);
        try
        {
            while (true)
            {
                if (batch.Count == 0)
                {
                    batch.Add(await registry.DequeueAsync(token));
                }

                Fill(batch, batchSize);
                try
                { await CommitAsync(batch, policy(), token); }
                catch (Exception) when (!token.IsCancellationRequested)
                {
                    lock (_gate)
                    {
                        _failed = true;
                    }

                    await Task.Delay(_retry, clock, token);
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            using var grace = new CancellationTokenSource(_shutdown, clock);
            while (!grace.IsCancellationRequested)
            {
                Fill(batch, batchSize);
                if (batch.Count == 0)
                {
                    break;
                }

                try
                {
                    await CommitAsync(batch, policy(), grace.Token);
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
                            await Task.Delay(_retry, clock, grace.Token);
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

    private void Fill(List<Run> batch, int size)
    {
        while (batch.Count < size && registry.TryDequeue(out var next))
        {
            batch.Add(next!);
        }

        lock (_gate)
        {
            _inFlight = batch.Count;
            _oldest = batch.Count == 0 ? null : batch.Min(r => r.Time);
        }
    }

    private async Task CommitAsync(List<Run> batch, Retention policy, CancellationToken token)
    {
        var cutoff = policy.Cutoff(clock.GetUtcNow());
        _ = batch.RemoveAll(r => r.Time < cutoff);
        if (batch.Count != 0)
        {
            await archive.AppendAsync(batch, token);
        }

        var loss = registry.Loss;
        if (loss.Recovering)
        {
            var empty = registry.Pending == 0;
            var recovered = empty && batch.Count != 0 && _drainedAt == loss.Count;
            if (recovered || loss.Count != _saved.Count)
            {
                var checkpoint = new HistoryLoss(loss.Count, !recovered,
                    [.. loss.Gaps.Where(gap => gap.Last >= cutoff)]);
                await archive.SaveLossAsync(checkpoint, token);
                registry.ConfirmLoss(loss, checkpoint);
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

    private static readonly TimeSpan _retry = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan _shutdown = TimeSpan.FromSeconds(10);
    private readonly Lock _gate = new();
    private DateTimeOffset? _oldest;
    private int _inFlight;
    private long _drainedAt;
    private HistoryLoss _saved = HistoryLoss.Empty;
    private bool _failed;
}
