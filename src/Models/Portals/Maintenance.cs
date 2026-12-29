namespace KeepWarm.Models;

/// <summary>
/// Scheduled calls are suppressed in this half-open UTC window.
/// </summary>
/// <param name="Portal">
/// Group of schedules.
/// </param>
/// <param name="Starts">
/// Inclusive start.
/// </param>
/// <param name="Ends">
/// Exclusive end.
/// </param>
public sealed record Maintenance(
    string Portal,
    DateTimeOffset Starts,
    DateTimeOffset Ends)
{
    /// <summary>
    /// Checks one timestamp against this window.
    /// </summary>
    /// <param name="instant">
    /// Timestamp to test.
    /// </param>
    /// <returns>
    /// Whether scheduled calls are suppressed.
    /// </returns>
    public bool Includes(DateTimeOffset instant) => instant >= Starts && instant < Ends;
}
