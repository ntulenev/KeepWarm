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
/// <param name="Portal">
/// Optional portal filter.
/// </param>
public sealed record RunQuery(
    Guid? JobId,
    DateTimeOffset? From,
    DateTimeOffset? To,
    string? Outcome,
    string? Trigger,
    int? Code,
    string? Cursor,
    string? Portal = null)
{
    /// <summary>
    /// Validates the range and decodes a stable composite cursor.
    /// </summary>
    /// <param name="now">
    /// Current UTC instant.
    /// </param>
    /// <param name="window">
    /// Optional preset.
    /// </param>
    /// <param name="runId">
    /// Direct event lookup.
    /// </param>
    /// <returns>
    /// Storage query.
    /// </returns>
    public HistoryFilter Filter(DateTimeOffset now, string? window = null, Guid? runId = null)
    {
        var until = To?.ToUniversalTime() ?? now;
        var period = runId != null ? new Period(DateTimeOffset.UnixEpoch, now, TimeSpan.FromDays(1))
            : From != null ? Period.Custom(From.Value, until) : Period.Select(window, until);
        DateTimeOffset? before = null;
        RunId? tie = null;
        if (Cursor != null)
        {
            if (Cursor.Split('.') is not [var instant, var id] ||
                !long.TryParse(instant, out var ticks) || !Guid.TryParse(id, out var key)
                || ticks < 0 || ticks > DateTimeOffset.MaxValue.Ticks)
            {
                throw new InvalidFieldException("cursor", "Invalid history cursor.");
            }
            before = new DateTimeOffset(ticks, TimeSpan.Zero);
            tie = new(key);
        }
        return new(period, JobId is { } job ? new JobId(job) : null,
            runId is { } run ? new RunId(run) : null,
            Outcome == null ? null : new(Outcome), Trigger == null ? null : new(Trigger),
            Code is { } status ? new(status) : null, before, tie, PortalName.Filter(Portal));
    }

    /// <summary>
    /// Renders a bounded page in descending order.
    /// </summary>
    /// <param name="snapshot">
    /// Current server state.
    /// </param>
    /// <param name="filter">
    /// Validated range.
    /// </param>
    /// <param name="page">
    /// Matching events with a lookahead row.
    /// </param>
    /// <param name="summary">
    /// Optional context requested by the history screen.
    /// </param>
    /// <returns>
    /// Redacted results and continuation cursor.
    /// </returns>
    public static object Page(Snapshot snapshot, HistoryFilter filter, IReadOnlyList<Run> page,
        object? summary = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        const int pageSize = HistoryFilter.LIMIT;
        var last = page.Take(pageSize).LastOrDefault();
        var live = snapshot.Jobs.Select(j => j.Job.Id).ToHashSet();
        var items = page.Take(pageSize).Select(r => View.Event(r, !live.Contains(r.JobId)));
        var cursor = page.Count > pageSize ? $"{last!.Time.UtcTicks}.{last.Id.Value}" : null;
        return summary == null
            ? new { instance = snapshot.Instance.Value, filter.Period.From, filter.Period.To, items, cursor }
            : new { instance = snapshot.Instance.Value, filter.Period.From, filter.Period.To, items, cursor, summary };
    }
}
