using System.Collections.Immutable;

namespace KeepWarm.Models;

/// <summary>
/// A half-open period without confirmed scheduler activity.
/// </summary>
public sealed record MonitoringGap
{
    /// <summary>
    /// Stores why monitoring stopped and any captured schedule evidence.
    /// </summary>
    /// <param name="from">
    /// Inclusive start.
    /// </param>
    /// <param name="to">
    /// Exclusive end.
    /// </param>
    /// <param name="cause">
    /// Source of the interruption.
    /// </param>
    /// <param name="schedules">
    /// Potential slots, or null when no snapshot was available.
    /// </param>
    public MonitoringGap(DateTimeOffset from, DateTimeOffset to, GapCause cause,
        ImmutableArray<GapSchedule>? schedules = null)
    {
        ArgumentNullException.ThrowIfNull(cause);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(to, from);
        if (schedules is { } ranges && (ranges.IsDefault ||
            ranges.Any(r => r == null || r.First < from || r.Last >= to)))
        {
            throw new ArgumentException("Invalid gap evidence.", nameof(schedules));
        }
        From = from;
        To = to;
        Cause = cause;
        Schedules = schedules;
    }

    /// <summary>
    /// Narrows the interruption and its saved slots to the requested range.
    /// </summary>
    /// <param name="from">
    /// Inclusive lower bound.
    /// </param>
    /// <param name="to">
    /// Exclusive upper bound.
    /// </param>
    internal MonitoringGap Clip(DateTimeOffset from, DateTimeOffset to)
    {
        var start = From < from ? from : From;
        var end = To > to ? to : To;
        return new(start, end, Cause, Schedules is { } ranges ?
            [.. ranges.Select(r => r.Clip(start, end)).OfType<GapSchedule>()] : null);
    }

    /// <summary>
    /// Inclusive start.
    /// </summary>
    public DateTimeOffset From { get; }

    /// <summary>
    /// Exclusive end.
    /// </summary>
    public DateTimeOffset To { get; }

    /// <summary>
    /// Evidence available when monitoring resumed.
    /// </summary>
    public GapCause Cause { get; }

    /// <summary>
    /// Whether the time was inferred from a missing heartbeat.
    /// </summary>
    public bool Estimated => Cause != GapCause.Restart;

    /// <summary>
    /// Potential slots, independent of actual metrics and uptime.
    /// </summary>
    public ImmutableArray<GapSchedule>? Schedules { get; }
}
