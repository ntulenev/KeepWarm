namespace KeepWarm.Models;

/// <summary>
/// Inclusive bounds on lost event times during a writer outage.
/// </summary>
/// <param name="First">
/// Earliest affected event.
/// </param>
/// <param name="Last">
/// Latest affected event.
/// </param>
public sealed record HistoryGap(DateTimeOffset First, DateTimeOffset Last)
{
    /// <summary>
    /// Earliest affected event, fixed together with the end.
    /// </summary>
    public DateTimeOffset First { get; } = First;

    /// <summary>
    /// Latest affected event.
    /// </summary>
    public DateTimeOffset Last { get; } = Last >= First ? Last :
        throw new ArgumentOutOfRangeException(nameof(Last));

    /// <summary>
    /// Includes an out-of-order skipped slot or a newly completed call.
    /// </summary>
    /// <param name="time">
    /// Lost event time.
    /// </param>
    public HistoryGap Include(DateTimeOffset time) =>
        new(time < First ? time : First, time > Last ? time : Last);
}
