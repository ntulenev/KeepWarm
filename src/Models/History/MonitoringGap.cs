namespace KeepWarm.Models;

/// <summary>
/// A half-open interval without confirmed scheduler activity.
/// </summary>
/// <param name="From">
/// Clean shutdown time or last reliable scheduler heartbeat.
/// </param>
/// <param name="To">
/// First confirmed activity after the interruption.
/// </param>
/// <param name="Estimated">
/// Whether the starting boundary comes from a heartbeat.
/// </param>
public sealed record MonitoringGap(DateTimeOffset From, DateTimeOffset To, bool Estimated)
{
    /// <summary>
    /// Inclusive start.
    /// </summary>
    public DateTimeOffset From { get; } = From;

    /// <summary>
    /// Exclusive end.
    /// </summary>
    public DateTimeOffset To { get; } = To > From ? To :
        throw new ArgumentOutOfRangeException(nameof(To));

    /// <summary>
    /// True for an uncertain boundary after an abrupt stop or missed heartbeat.
    /// </summary>
    public bool Estimated { get; } = Estimated;
}
