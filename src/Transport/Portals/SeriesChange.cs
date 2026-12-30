using System.Globalization;

using KeepWarm.Models;

namespace KeepWarm.Transport;

/// <summary>
/// Wire format for a proposed portal schedule. Omit revision on creation.
/// </summary>
/// <param name="Portal">
/// Existing portal.
/// </param>
/// <param name="Frequency">
/// Daily or weekly recurrence.
/// </param>
/// <param name="LocalTime">
/// Civil time formatted as HH:mm.
/// </param>
/// <param name="Zone">
/// UTC or an IANA zone identifier.
/// </param>
/// <param name="DurationMinutes">
/// Elapsed minutes.
/// </param>
/// <param name="Enabled">
/// Enable or pause this rule.
/// </param>
/// <param name="Days">
/// Weekday names on weekly rules.
/// </param>
/// <param name="Revision">
/// Version from the most recent read.
/// </param>
/// <param name="Announce">
/// Administrator opt-in for public timing.
/// </param>
public sealed record SeriesChange(string? Portal, string? Frequency, string? LocalTime,
    string? Zone, int DurationMinutes, bool? Enabled, string[]? Days = null,
    long? Revision = null, bool Announce = false)
{
    /// <summary>
    /// Normalizes an explicit schedule and assigns the next revision.
    /// </summary>
    public MaintenanceSeries Parse()
    {
        if (string.IsNullOrWhiteSpace(Portal) || Enabled == null || Revision is <= 0 or long.MaxValue)
        {
            throw new InvalidFieldException("portal", "Choose a portal, enabled state and valid revision.");
        }

        if (string.IsNullOrWhiteSpace(Zone) || !TimeZoneInfo.TryFindSystemTimeZoneById(Zone, out var zone) ||
            !(zone.HasIanaId || zone.Id == "UTC"))
        {
            throw new InvalidFieldException("zone", "Choose UTC or an IANA time zone such as Europe/Berlin.");
        }

        if (!TimeOnly.TryParseExact(LocalTime, "HH:mm", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var start))
        {
            throw new InvalidFieldException("localTime", "Enter a local time as HH:mm.");
        }

        const int daysPerWeek = 7;
        var days = Frequency switch
        {
            "daily" when Days is null or [] => Enum.GetValues<DayOfWeek>(),
            "weekly" when Days is { Length: > 0 and < daysPerWeek } => [.. Days.Select(ParseDay)],
            _ => throw new InvalidFieldException("days", "Choose daily or select one to six weekdays.")
        };
        return new(new(Portal), new((Revision ?? 0) + 1), zone, start, days,
            TimeSpan.FromMinutes(DurationMinutes), Enabled.Value, Announce);
    }

    private static DayOfWeek ParseDay(string day) =>
        Enum.TryParse<DayOfWeek>(day, true, out var value) && Enum.IsDefined(value) &&
        string.Equals(value.ToString(), day, StringComparison.OrdinalIgnoreCase) ? value :
            throw new InvalidFieldException("days", "Use full weekday names.");
}
