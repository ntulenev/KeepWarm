using KeepWarm.Models;

namespace KeepWarm.Transport;

/// <summary>
/// History filters and an optional cursor.
/// </summary>
/// <param name="JobId">
/// Specific schedule.
/// </param>
/// <param name="From">
/// Inclusive UTC instant.
/// </param>
/// <param name="To">
/// Exclusive UTC instant.
/// </param>
/// <param name="Outcome">
/// Outcome filter.
/// </param>
/// <param name="Trigger">
/// Manual or scheduled.
/// </param>
/// <param name="Code">
/// Exact HTTP status.
/// </param>
/// <param name="Cursor">
/// Time and event identifier.
/// </param>
public sealed record RunQuery(
    Guid? JobId,
    DateTimeOffset? From,
    DateTimeOffset? To,
    string? Outcome,
    string? Trigger,
    int? Code,
    string? Cursor)
{
    /// <summary>
    /// Reads one newest-first page using event time and identifier.
    /// </summary>
    /// <param name="snapshot">
    /// Current server state.
    /// </param>
    /// <returns>
    /// Paged records with the next cursor.
    /// </returns>
    public object Page(Snapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        const int pageSize = 100;
        var until = To ?? snapshot.Now;
        var since = From ?? until.AddHours(-1);
        var events = snapshot.Runs.Reverse()
            .Where(r => r.Time >= since && r.Time < until)
            .Where(r => JobId == null || r.JobId.Value == JobId)
            .Where(r => Outcome == null || r.Outcome == Outcome)
            .Where(r => Code == null || r.Result?.Code == Code)
            .Where(r => Trigger == null || Trigger == (r.Due == null ? "manual" : "scheduled"));
        if (Cursor != null)
        {
            if (Cursor.Split('.') is not [var instant, var id] ||
                !long.TryParse(instant, out var ticks) || !Guid.TryParse(id, out var key))
            {
                throw new InvalidFieldException("cursor", "Invalid history cursor.");
            }

            events = events.Where(r => r.Time.UtcTicks < ticks ||
                (r.Time.UtcTicks == ticks && r.Id.Value.CompareTo(key) < 0));
        }
        var page = events.Take(pageSize + 1).ToArray();
        var last = page.Take(pageSize).LastOrDefault();
        var live = snapshot.Jobs.Select(j => j.Job.Id).ToHashSet();
        return new
        {
            snapshot.Instance,
            from = since,
            to = until,
            items = page.Take(pageSize).Select(r => View.Event(r, !live.Contains(r.JobId))),
            cursor = page.Length > pageSize ? $"{last!.Time.UtcTicks}.{last.Id.Value}" : null
        };
    }
}
