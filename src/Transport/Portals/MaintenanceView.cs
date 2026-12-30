using System.Globalization;

using KeepWarm.Models;

namespace KeepWarm.Transport;

/// <summary>
/// Projects the same maintenance calendar for the backoffice and agents.
/// </summary>
public static class MaintenanceView
{
    /// <summary>
    /// Projects only changes that the current calendar can accept.
    /// </summary>
    /// <param name="series">
    /// Proposed replacement rule.
    /// </param>
    /// <param name="snapshot">
    /// Consistent calendar and current time.
    /// </param>
    public static object Preview(MaintenanceSeries series, Snapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(snapshot);
        series.ValidateReplacement(snapshot);
        return Describe(series, snapshot.Now);
    }

    /// <summary>
    /// Lists saved rules and unexpired one-off windows.
    /// </summary>
    /// <param name="state">
    /// Single server snapshot.
    /// </param>
    /// <param name="portal">
    /// Optional portal filter.
    /// </param>
    public static object Overview(Snapshot state, PortalName? portal)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new
        {
            state.Now,
            series = state.Series.Where(s => portal == null || s.Portal == portal)
                .Select(s => Describe(s, state.Now)),
            windows = state.Windows.Where(w => w.Ends > state.Now && (portal == null || w.Portal == portal))
                .Select(w => new { portal = w.Portal.Value, w.Starts, w.Ends, w.Announce })
        };
    }

    /// <summary>
    /// Shows the rule and its next five occurrences, even while disabled.
    /// </summary>
    /// <param name="series">
    /// Saved or proposed recurrence.
    /// </param>
    /// <param name="now">
    /// Server clock used to compute future occurrences.
    /// </param>
    public static object Describe(MaintenanceSeries series, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(series);
        return new
        {
            portal = series.Portal.Value,
            revision = series.Revision.Value,
            frequency = series.Days.Length == Enum.GetValues<DayOfWeek>().Length ? "daily" : "weekly",
            days = series.Days.Select(d => d.ToString()),
            localTime = series.Start.ToString("HH:mm", CultureInfo.InvariantCulture),
            zone = series.Zone.Id,
            durationMinutes = (int)series.Duration.TotalMinutes,
            series.Enabled,
            series.Announce,
            series.Skipped,
            upcoming = series.Upcoming(now).Select(w => new { w.Starts, w.Ends })
        };
    }
}
