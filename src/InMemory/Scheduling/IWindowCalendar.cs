using System.Collections.Immutable;

using KeepWarm.Models;

namespace KeepWarm.InMemory;

/// <summary>
/// Owns maintenance windows indexed by portal.
/// </summary>
internal interface IWindowCalendar
{
    /// <summary>
    /// Changes on any edit to a window or recurring rule.
    /// </summary>
    long Version { get; }

    /// <summary>
    /// Captures the current set of maintenance windows.
    /// </summary>
    ImmutableArray<Maintenance> Read();

    /// <summary>
    /// Looks up the window for one portal.
    /// </summary>
    /// <param name="portal">
    /// Portal label.
    /// </param>
    Maintenance? Find(PortalName portal);

    /// <summary>
    /// Replaces or clears one maintenance window.
    /// </summary>
    /// <param name="portal">
    /// Portal label.
    /// </param>
    /// <param name="window">
    /// New window or null to clear.
    /// </param>
    void Set(PortalName portal, Maintenance? window);

    /// <summary>
    /// Returns the immutable rules used for reporting.
    /// </summary>
    ImmutableArray<MaintenanceSeries> Series { get; }

    /// <summary>
    /// Looks up the repeating rule for one portal.
    /// </summary>
    /// <param name="portal">
    /// Owning portal.
    /// </param>
    MaintenanceSeries? Recurring(PortalName portal);

    /// <summary>
    /// Replaces a portal rule.
    /// </summary>
    /// <param name="series">
    /// Committed rule.
    /// </param>
    void SetSeries(MaintenanceSeries series);
}
