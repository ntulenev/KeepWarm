using System.Collections.Immutable;

namespace KeepWarm.Models;

/// <summary>
/// One portal's repeating local start and elapsed-time duration.
/// </summary>
public sealed record MaintenanceSeries
{
    /// <summary>
    /// Validates an immutable schedule on selected weekdays or every day.
    /// </summary>
    /// <param name="portal">
    /// Portal receiving maintenance.
    /// </param>
    /// <param name="revision">
    /// Monotonic configuration version.
    /// </param>
    /// <param name="zone">
    /// IANA time zone or UTC.
    /// </param>
    /// <param name="start">
    /// Civil start time to minute precision.
    /// </param>
    /// <param name="days">
    /// Distinct weekdays in the selected zone.
    /// </param>
    /// <param name="duration">
    /// Elapsed time between one minute and one day.
    /// </param>
    /// <param name="enabled">
    /// Whether to suppress scheduled calls.
    /// </param>
    /// <param name="announce">
    /// Show the window for approved public services.
    /// </param>
    /// <param name="skipped">
    /// UTC start of a single skipped occurrence.
    /// </param>
    public MaintenanceSeries(PortalName portal, Revision revision, TimeZoneInfo zone, TimeOnly start,
        IEnumerable<DayOfWeek> days, TimeSpan duration, bool enabled, bool announce,
        DateTimeOffset? skipped = null)
    {
        ArgumentNullException.ThrowIfNull(days);
        ArgumentNullException.ThrowIfNull(zone);
        if (revision.Value <= 0 || start.Ticks % TimeSpan.TicksPerMinute != 0 ||
            duration < TimeSpan.FromMinutes(1) || duration >= TimeSpan.FromDays(1) ||
            duration.Ticks % TimeSpan.TicksPerMinute != 0)
        {
            throw new InvalidFieldException("durationMinutes", "Use whole minutes from 1 to 1439.");
        }

        Days = [.. days.Order()];
        if (Days.Length == 0 || Days.Any(d => !Enum.IsDefined(d)) || Days.Distinct().Count() != Days.Length)
        {
            throw new InvalidFieldException("days", "Choose distinct weekdays.");
        }

        Portal = portal;
        Revision = revision;
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(zone.Id, out var saved) ||
            !(saved.HasIanaId || saved.Id == "UTC") || !saved.HasSameRules(zone))
        {
            throw new InvalidFieldException("zone", "Choose UTC or an IANA time zone.");
        }
        Zone = saved;
        Start = start;
        Duration = duration;
        Enabled = enabled;
        Announce = announce;
        if (skipped is { } instant && On(Day(instant))?.Starts != instant)
        {
            throw new InvalidFieldException("skipped", "Choose an actual scheduled start.");
        }
        Skipped = skipped?.ToUniversalTime();
    }

    /// <summary>
    /// Owning portal.
    /// </summary>
    public PortalName Portal { get; }

    /// <summary>
    /// Revision used for optimistic updates.
    /// </summary>
    public Revision Revision { get; }

    /// <summary>
    /// Local time zone for civil start times.
    /// </summary>
    public TimeZoneInfo Zone { get; }

    /// <summary>
    /// Local time of day.
    /// </summary>
    public TimeOnly Start { get; }

    /// <summary>
    /// Weekdays on which the rule starts.
    /// </summary>
    public ImmutableArray<DayOfWeek> Days { get; }

    /// <summary>
    /// Elapsed suppression time.
    /// </summary>
    public TimeSpan Duration { get; }

    /// <summary>
    /// Whether the rule applies.
    /// </summary>
    public bool Enabled { get; }

    /// <summary>
    /// Whether to show the window on approved services.
    /// </summary>
    public bool Announce { get; }

    /// <summary>
    /// One omitted start in UTC.
    /// </summary>
    public DateTimeOffset? Skipped { get; }

    /// <summary>
    /// Checks all local dates within one elapsed duration.
    /// </summary>
    /// <param name="instant">
    /// Slot or completion time.
    /// </param>
    public bool Includes(DateTimeOffset instant)
    {
        if (!Enabled)
        {
            return false;
        }

        return Active(instant) != null;
    }

    /// <summary>
    /// Previews the next five starts, excluding the skipped occurrence.
    /// </summary>
    /// <param name="now">
    /// Exclusive lower bound for starts.
    /// </param>
    public ImmutableArray<Maintenance> Upcoming(DateTimeOffset now)
    {
        const int count = 5;
        const int searchDays = 56;
        var day = Day(now);
        var result = ImmutableArray.CreateBuilder<Maintenance>();
        for (var i = 0; i < searchDays && result.Count < count; i++)
        {
            if (On(day.AddDays(i)) is { } window && window.Starts > now)
            {
                result.Add(window);
            }
        }

        return result.ToImmutable();
    }

    /// <summary>
    /// Finds an active window or the next planned occurrence.
    /// </summary>
    /// <param name="now">
    /// Current server time.
    /// </param>
    public Maintenance? CurrentOrNext(DateTimeOffset now)
    {
        if (!Enabled)
        {
            return null;
        }

        return Active(now) ?? Upcoming(now).FirstOrDefault();
    }

    /// <summary>
    /// Skips only the future occurrence explicitly reviewed by the operator.
    /// </summary>
    /// <param name="now">
    /// Time of acceptance.
    /// </param>
    /// <param name="expected">
    /// Expected start from the preview.
    /// </param>
    public MaintenanceSeries SkipNext(DateTimeOffset now, DateTimeOffset expected)
    {
        if (!Enabled || Skipped + Duration > now || Upcoming(now).FirstOrDefault()?.Starts != expected)
        {
            throw new RejectedException(RejectionCode.Stale);
        }

        return new(Portal, Revision.Next(Revision), Zone, Start, Days, Duration, Enabled, Announce, expected);
    }

    /// <summary>
    /// Checks a proposed replacement against the current calendar.
    /// </summary>
    /// <param name="snapshot">
    /// Current jobs, saved rules and server time.
    /// </param>
    public void ValidateReplacement(Snapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var current = snapshot.Series.FirstOrDefault(s => s.Portal == Portal);
        if (Revision.Value - 1 != (current?.Revision.Value ?? 0))
        {
            throw new RejectedException(RejectionCode.Stale);
        }
        if ((current == null || Enabled) && !snapshot.Jobs.Any(j => j.Job.Spec.Portal == Portal))
        {
            throw new RejectedException(RejectionCode.Missing);
        }
    }

    /// <summary>
    /// Skips the start reviewed by the operator on the selected revision.
    /// </summary>
    /// <param name="snapshot">
    /// Current rules and server time.
    /// </param>
    /// <param name="portal">
    /// Selected portal.
    /// </param>
    /// <param name="revision">
    /// Reviewed revision.
    /// </param>
    /// <param name="start">
    /// Reviewed occurrence.
    /// </param>
    public static MaintenanceSeries SkipReviewed(Snapshot snapshot, PortalName portal,
        Revision revision, DateTimeOffset start)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var current = snapshot.Series.FirstOrDefault(s => s.Portal == portal);
        if (current == null || current.Revision != revision)
        {
            throw new RejectedException(RejectionCode.Stale);
        }
        return current.SkipNext(snapshot.Now, start);
    }

    private Maintenance? Active(DateTimeOffset instant)
    {
        // Spring clock changes can put two local midnights inside one elapsed day.
        var earliest = instant.UtcTicks < Duration.Ticks ? DateTimeOffset.MinValue :
            instant.ToUniversalTime() - Duration;
        var last = Day(instant);
        for (var date = Day(earliest); date <= last; date = date.AddDays(1))
        {
            if (On(date) is { } window && window.Includes(instant))
            {
                return window;
            }
        }

        return null;
    }

    private DateOnly Day(DateTimeOffset instant) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, Zone).DateTime);

    private Maintenance? On(DateOnly day)
    {
        if (!Days.Contains(day.DayOfWeek))
        {
            return null;
        }

        var local = day.ToDateTime(Start);
        if (Zone.IsInvalidTime(local))
        {
            return null;
        }

        // A repeated local time runs once at its earlier instant.
        var offset = Zone.IsAmbiguousTime(local) ? Zone.GetAmbiguousTimeOffsets(local).Max() : Zone.GetUtcOffset(local);
        var start = new DateTimeOffset(local, offset).ToUniversalTime();
        return start == Skipped ? null : new(Portal, start, start + Duration, Announce);
    }
}
