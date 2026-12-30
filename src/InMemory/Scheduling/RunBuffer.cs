using System.Collections.Immutable;
using System.Threading.Channels;

using KeepWarm.Models;

namespace KeepWarm.InMemory;

/// <summary>
/// Owns the recent run tail, pending channel and cumulative loss state.
/// </summary>
/// <param name="capacity">
/// Maximum backlog size.
/// </param>
/// <param name="start">
/// Start of the process coverage interval.
/// </param>
internal sealed class RunBuffer(int capacity, DateTimeOffset start) : IRunBuffer
{
    /// <inheritdoc/>
    public DateTimeOffset Coverage { get; private set; } = start;

    /// <inheritdoc/>
    public Retention Policy { get; set; } = new(new(1), start, DateTimeOffset.UnixEpoch);

    /// <inheritdoc/>
    public ImmutableArray<Run> Read() => [.. _history];

    /// <inheritdoc/>
    public ValueTask<Run> DequeueAsync(CancellationToken token) =>
        _pending.Reader.ReadAsync(token);

    /// <inheritdoc/>
    public bool TryDequeue(out Run? item) => _pending.Reader.TryRead(out item);

    /// <inheritdoc/>
    public int Pending => _pending.Reader.Count;

    /// <inheritdoc/>
    public HistoryLoss Loss => _loss;

    /// <inheritdoc/>
    public void ConfirmLoss(HistoryLoss expected, HistoryLoss saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        if (ReferenceEquals(_loss, expected))
        {
            _loss = saved;
        }
    }

    /// <inheritdoc/>
    public void Append(Run run)
    {
        if (!_pending.Writer.TryWrite(run))
        {
            _loss = _loss.Record(run.Time);
        }

        _ = _history.Add(run);
        if (_history.Count <= Math.Min(RECENT, capacity))
        {
            return;
        }

        var first = _history.Min!;
        _ = _history.Remove(first);
        if (Coverage <= first.Time)
        {
            Coverage = first.Time.AddTicks(1);
        }
    }

    /// <inheritdoc/>
    public void Expire(DateTimeOffset cutoff)
    {
        while (_history.Min is { } first && first.Time < cutoff)
        {
            _ = _history.Remove(first);
        }
    }

    private const int RECENT = 256;
    private readonly Channel<Run> _pending = Channel.CreateBounded<Run>(capacity);
    private volatile HistoryLoss _loss = HistoryLoss.Empty;
    private readonly SortedSet<Run> _history = new(Comparer<Run>.Create((a, b) =>
        a.Time == b.Time ? a.Id.Value.CompareTo(b.Id.Value) : a.Time.CompareTo(b.Time)));
}
