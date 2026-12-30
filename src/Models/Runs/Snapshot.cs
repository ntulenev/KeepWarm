using System.Collections.Immutable;

namespace KeepWarm.Models;

/// <summary>
/// Shared process snapshot for dashboard and history.
/// </summary>
/// <param name="Instance">
/// Unique process identifier.
/// </param>
/// <param name="Started">
/// Startup time.
/// </param>
/// <param name="Now">
/// Exclusive UTC cutoff.
/// </param>
/// <param name="Heartbeat">
/// Last scheduler tick.
/// </param>
/// <param name="Coverage">
/// Beginning of reliable coverage.
/// </param>
/// <param name="Jobs">
/// Current catalogue.
/// </param>
/// <param name="Runs">
/// Retained events.
/// </param>
/// <param name="Windows">
/// Portal maintenance windows.
/// </param>
public sealed record Snapshot(
    InstanceId Instance,
    DateTimeOffset Started,
    DateTimeOffset Now,
    DateTimeOffset Heartbeat,
    DateTimeOffset Coverage,
    ImmutableArray<JobView> Jobs,
    ImmutableArray<Run> Runs,
    ImmutableArray<Maintenance> Windows = default)
{
    /// <summary>
    /// One-off windows, including an empty collection for legacy snapshots.
    /// </summary>
    public ImmutableArray<Maintenance> Windows { get; init; } = Windows.IsDefault ? [] : Windows;

    /// <summary>
    /// In-process version invalidating cached reports after calendar changes.
    /// </summary>
    public long CalendarVersion { get; init; }

    /// <summary>
    /// Immutable repeating rules in effect for the catalogue.
    /// </summary>
    public ImmutableArray<MaintenanceSeries> Series { get; init; } = [];

    /// <summary>
    /// Checks manual windows and recurring rules at the requested instant.
    /// </summary>
    /// <param name="portal">
    /// Current portal label.
    /// </param>
    /// <param name="instant">
    /// Server time or scheduled due slot.
    /// </param>
    public bool Suppressed(PortalName portal, DateTimeOffset instant) =>
        Windows.Any(w => w.Portal == portal && w.Includes(instant)) ||
        Series.Any(s => s.Portal == portal && s.Includes(instant));

    /// <summary>
    /// Finds the first relevant window with active windows taking precedence.
    /// </summary>
    /// <param name="portal">
    /// Internal portal.
    /// </param>
    /// <param name="announcedOnly">
    /// Restrict results to explicitly announced windows.
    /// </param>
    public Maintenance? NextWindow(PortalName portal, bool announcedOnly = false)
    {
        var once = Windows.FirstOrDefault(w => w.Portal == portal && w.Ends > Now &&
            (!announcedOnly || w.Announce));
        var repeat = Series.FirstOrDefault(s => s.Portal == portal && (!announcedOnly || s.Announce))
            ?.CurrentOrNext(Now);
        return once == null || repeat?.Starts < once.Starts ? repeat : once;
    }
}
