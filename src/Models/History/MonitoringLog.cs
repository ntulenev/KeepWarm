using System.Collections.Immutable;

namespace KeepWarm.Models;

/// <summary>
/// The single scheduler checkpoint and its retained interruptions.
/// </summary>
public sealed record MonitoringLog
{
    /// <summary>
    /// Restores an ordered, non-overlapping history.
    /// </summary>
    /// <param name="since">
    /// First tracked instant.
    /// </param>
    /// <param name="observed">
    /// Latest persisted heartbeat or shutdown.
    /// </param>
    /// <param name="stopped">
    /// Whether a graceful shutdown closed this session.
    /// </param>
    /// <param name="gaps">
    /// Retained interruptions ordered by time.
    /// </param>
    public MonitoringLog(DateTimeOffset since, DateTimeOffset observed, bool stopped,
        ImmutableArray<MonitoringGap> gaps)
    {
        if (since > observed || gaps.IsDefault)
        {
            throw new ArgumentException("Invalid checkpoint.", nameof(observed));
        }

        var previous = since;
        foreach (var gap in gaps)
        {
            if (gap == null || gap.From < previous || gap.To > observed)
            {
                throw new ArgumentException("Incompatible monitoring gaps.", nameof(gaps));
            }
            previous = gap.To;
        }

        Since = since;
        Observed = observed;
        Stopped = stopped;
        Gaps = gaps;
    }

    /// <summary>
    /// Records a scheduler observation without inferring individual job outcomes.
    /// </summary>
    /// <param name="instant">
    /// Scheduler heartbeat or shutdown instant.
    /// </param>
    /// <param name="cutoff">
    /// Earliest retained time.
    /// </param>
    /// <param name="restart">
    /// Whether this is the first sample in a new host.
    /// </param>
    /// <param name="stopping">
    /// Whether dispatch is ending cleanly.
    /// </param>
    /// <param name="schedule">
    /// Catalogue at recovery, when available.
    /// </param>
    public MonitoringLog Advance(DateTimeOffset instant, DateTimeOffset cutoff,
        bool restart, bool stopping, Snapshot? schedule = null)
    {
        if (restart && stopping)
        {
            throw new ArgumentException("Conflicting session boundaries.", nameof(stopping));
        }
        if (instant <= Observed)
        {
            return this;
        }

        var gaps = Gaps;
        if (!gaps.IsEmpty && gaps[0].To <= cutoff)
        {
            gaps = [.. gaps.Where(g => g.To > cutoff)];
        }

        var delay = instant - Observed;
        if (Stopped || (restart && delay >= Interval) || delay > Interval * MISSED_INTERVALS)
        {
            var start = Observed > cutoff ? Observed : cutoff;
            if (start < instant)
            {
                var cause = Stopped ? GapCause.Restart :
                    restart ? GapCause.Unclean : GapCause.Heartbeat;
                gaps = gaps.Add(new(start, instant, cause, schedule == null ?
                    null : GapSchedule.Capture(schedule, start, instant)));
            }
        }

        return new(Since, instant, stopping, gaps);
    }

    /// <summary>
    /// Measures only the portion of a report for which monitoring was tracked.
    /// </summary>
    /// <param name="from">
    /// Report start after retention.
    /// </param>
    /// <param name="to">
    /// Exclusive report end, bounded by the current time.
    /// </param>
    /// <param name="now">
    /// Optional observation time for detecting a currently stalled heartbeat.
    /// </param>
    public MonitoringCoverage? Measure(DateTimeOffset from, DateTimeOffset to,
        DateTimeOffset? now = null)
    {
        var start = from > Since ? from : Since;
        if (start >= to)
        {
            return null;
        }
        var pending = to > Observed && (Stopped || (now ?? to) - Observed > Interval * MISSED_INTERVALS);
        var gaps = pending ? Gaps.Add(new(Observed, to,
            Stopped ? GapCause.Restart : GapCause.Pending)) : Gaps;
        return new(start, to, gaps);
    }

    /// <summary>
    /// First tracked instant across restarts.
    /// </summary>
    public DateTimeOffset Since { get; }

    /// <summary>
    /// Last confirmed instant.
    /// </summary>
    public DateTimeOffset Observed { get; }

    /// <summary>
    /// Whether the last session ended gracefully.
    /// </summary>
    public bool Stopped { get; }

    /// <summary>
    /// Chronologically ordered retained gaps.
    /// </summary>
    public ImmutableArray<MonitoringGap> Gaps { get; }

    /// <summary>
    /// Interruption ending at this checkpoint, if any.
    /// </summary>
    public MonitoringGap? Resumed => !Gaps.IsEmpty && Gaps[^1].To == Observed ? Gaps[^1] : null;

    /// <summary>
    /// One shared checkpoint per interval for the entire scheduler.
    /// </summary>
    public static TimeSpan Interval { get; } = TimeSpan.FromSeconds(10);

    private const int MISSED_INTERVALS = 2;
}
