namespace KeepWarm.Models;

/// <summary>
/// A nonempty half-open UTC window suppressing one portal's scheduled requests.
/// </summary>
public sealed record Maintenance
{
    /// <summary>
    /// Creates a window using the same precision as PostgreSQL.
    /// </summary>
    /// <param name="portal">
    /// Affected portal.
    /// </param>
    /// <param name="starts">
    /// Inclusive start.
    /// </param>
    /// <param name="ends">
    /// Exclusive end.
    /// </param>
    /// <param name="announce">
    /// Show the dates only for approved public services.
    /// </param>
    public Maintenance(PortalName portal, DateTimeOffset starts, DateTimeOffset ends, bool announce = false)
    {
        Portal = portal;
        Announce = announce;
        Starts = Normalize(starts);
        Ends = Normalize(ends);
        if (Ends <= Starts)
        {
            throw new InvalidFieldException("ends", "The end must follow the start.");
        }
    }

    /// <summary>
    /// Portal whose automatic calls are suppressed.
    /// </summary>
    public PortalName Portal { get; }

    /// <summary>
    /// Inclusive start in UTC.
    /// </summary>
    public DateTimeOffset Starts { get; }

    /// <summary>
    /// Exclusive end in UTC.
    /// </summary>
    public DateTimeOffset Ends { get; }

    /// <summary>
    /// Tests a scheduled slot or dispatch time.
    /// </summary>
    /// <param name="instant">
    /// Time to check.
    /// </param>
    /// <returns>
    /// Whether automatic calls are suppressed.
    /// </returns>
    public bool Includes(DateTimeOffset instant) => instant >= Starts && instant < Ends;

    /// <summary>
    /// Whether to display dates for approved services.
    /// </summary>
    public bool Announce { get; }

    private static DateTimeOffset Normalize(DateTimeOffset value) =>
        new(value.UtcTicks - (value.UtcTicks % TimeSpan.TicksPerMicrosecond), TimeSpan.Zero);
}
