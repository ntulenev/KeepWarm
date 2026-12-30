using System.Collections.Immutable;

namespace KeepWarm.Models;

/// <summary>
/// A contiguous range of potential slots outside known maintenance.
/// </summary>
public sealed record GapSchedule
{
    /// <summary>
    /// Restores redacted schedule evidence captured when monitoring resumed.
    /// </summary>
    /// <param name="job">
    /// Schedule identifier.
    /// </param>
    /// <param name="name">
    /// Label at recovery.
    /// </param>
    /// <param name="portal">
    /// Portal at recovery.
    /// </param>
    /// <param name="first">
    /// First possible slot in the range.
    /// </param>
    /// <param name="interval">
    /// Distance between slots.
    /// </param>
    /// <param name="count">
    /// Number of possible slots.
    /// </param>
    public GapSchedule(JobId job, JobName name, PortalName portal,
        DateTimeOffset first, ScheduleInterval interval, int count)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(interval);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        if (job == default)
        {
            throw new ArgumentException("Missing schedule.", nameof(job));
        }

        Job = job;
        Name = name;
        Portal = portal;
        First = first;
        Interval = interval;
        Count = count;
        Last = first.AddSeconds((long)(count - 1) * interval.Seconds);
    }

    /// <summary>
    /// Captures candidates once using the cadence and calendar at recovery.
    /// </summary>
    /// <param name="snapshot">
    /// Available schedules and maintenance windows.
    /// </param>
    /// <param name="from">
    /// Inclusive start of the interruption.
    /// </param>
    /// <param name="to">
    /// Exclusive end of the interruption.
    /// </param>
    internal static ImmutableArray<GapSchedule> Capture(Snapshot snapshot,
        DateTimeOffset from, DateTimeOffset to)
    {
        var ranges = ImmutableArray.CreateBuilder<GapSchedule>();
        foreach (var view in snapshot.Jobs)
        {
            var job = view.Job;
            if (job.ResumeAt(from) is not { } slot || slot >= to)
            {
                continue;
            }

            var spec = job.Spec;
            var once = snapshot.Windows.FirstOrDefault(w => w.Portal == spec.Portal);
            var series = snapshot.Series.FirstOrDefault(s => s.Portal == spec.Portal);
            while (slot < to)
            {
                var window = series?.CurrentOrNext(slot);
                if (once?.Ends > slot && (window == null || once.Starts < window.Starts))
                {
                    window = once;
                }

                var end = window != null && window.Starts < to ? window.Starts : to;
                if (slot < end)
                {
                    ranges.Add(new(job.Id, spec.Name, spec.Portal, slot,
                        spec.Interval, Slots(slot, end, spec.Interval)));
                }

                if (window == null || window.Ends >= to)
                {
                    break;
                }
                slot = spec.Interval.AtOrAfter(slot, window.Ends);
            }
        }
        return ranges.ToImmutable();
    }

    /// <summary>
    /// Intersects a saved range with the selected reporting window.
    /// </summary>
    /// <param name="from">
    /// Inclusive start.
    /// </param>
    /// <param name="to">
    /// Exclusive end.
    /// </param>
    internal GapSchedule? Clip(DateTimeOffset from, DateTimeOffset to)
    {
        if (Last < from || First >= to)
        {
            return null;
        }
        var first = Interval.AtOrAfter(First, from);
        if (first >= to)
        {
            return null;
        }
        var end = Last < to ? Last.AddTicks(1) : to;
        return new(Job, Name, Portal, first, Interval, Slots(first, end, Interval));
    }

    private static int Slots(DateTimeOffset first, DateTimeOffset end,
        ScheduleInterval interval) =>
        checked((int)((((end - first).Ticks - 1) /
            TimeSpan.FromSeconds(interval.Seconds).Ticks) + 1));

    /// <summary>
    /// Schedule identifier.
    /// </summary>
    public JobId Job { get; }
    /// <summary>
    /// Historical display label.
    /// </summary>
    public JobName Name { get; }
    /// <summary>
    /// Historical portal.
    /// </summary>
    public PortalName Portal { get; }
    /// <summary>
    /// First possible slot.
    /// </summary>
    public DateTimeOffset First { get; }
    /// <summary>
    /// Last possible slot.
    /// </summary>
    public DateTimeOffset Last { get; }
    /// <summary>
    /// Spacing between slots.
    /// </summary>
    public ScheduleInterval Interval { get; }
    /// <summary>
    /// Number of slots, independent of recorded results.
    /// </summary>
    public int Count { get; }
}
