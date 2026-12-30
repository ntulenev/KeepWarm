using System.Collections.Immutable;

namespace KeepWarm.Models;

/// <summary>
/// Bounded loss evidence independent of current writer readiness.
/// </summary>
public sealed record HistoryLoss
{
    /// <summary>
    /// Restores the last durable writer checkpoint.
    /// </summary>
    /// <param name="count">
    /// Cumulative number of dropped rows.
    /// </param>
    /// <param name="recovering">
    /// Whether a fresh write is still required.
    /// </param>
    /// <param name="gaps">
    /// Retained outage windows in observation order.
    /// </param>
    public HistoryLoss(long count, bool recovering, ImmutableArray<HistoryGap> gaps)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (gaps.IsDefault || gaps.Length > LIMIT || gaps.Length > count ||
            (recovering && count == 0) || gaps.Any(gap => gap == null))
        {
            throw new ArgumentException("Inconsistent lost history.", nameof(gaps));
        }

        Count = count;
        Recovering = recovering;
        Gaps = gaps;
    }

    /// <summary>
    /// Cumulative number of dropped rows.
    /// </summary>
    public long Count { get; }

    /// <summary>
    /// True until the backlog drains and a fresh batch commits.
    /// </summary>
    public bool Recovering { get; }

    /// <summary>
    /// Known lost event windows.
    /// </summary>
    public ImmutableArray<HistoryGap> Gaps { get; }

    /// <summary>
    /// Records a drop without growing memory with the outage length.
    /// </summary>
    /// <param name="time">
    /// Lost event instant.
    /// </param>
    public HistoryLoss Record(DateTimeOffset time)
    {
        var gaps = Gaps;
        if (Recovering && gaps.Length != 0)
        {
            gaps = gaps.SetItem(gaps.Length - 1, gaps[^1].Include(time));
        }
        else
        {
            if (gaps.Length == LIMIT)
            {
                var combined = gaps[0].Include(gaps[1].First).Include(gaps[1].Last);
                gaps = gaps.RemoveAt(0).SetItem(0, combined);
            }

            gaps = gaps.Add(new(time, time));
        }

        return new(checked(Count + 1), true, gaps);
    }

    /// <summary>
    /// Initial state before any history was lost.
    /// </summary>
    public static HistoryLoss Empty { get; } = new(0, false, []);

    private const int LIMIT = 128;
}
