using System.Collections.Immutable;

using KeepWarm.Models;

namespace KeepWarm.Abstractions.Ports;

/// <summary>
/// Updates the live portal calendar.
/// </summary>
public interface IPortalRegistry : IRegistryView
{
    /// <summary>
    /// Replaces a portal window under the scheduling lock.
    /// </summary>
    /// <param name="portal">
    /// Label.
    /// </param>
    /// <param name="window">
    /// New time bounds or null to resume.
    /// </param>
    void SetWindow(PortalName portal, Maintenance? window);

    /// <summary>
    /// Finds recurring pauses without copying the run history.
    /// </summary>
    ImmutableArray<PortalName> ActiveSeries();

    /// <summary>
    /// Installs the committed recurring rule under the schedule lock.
    /// </summary>
    /// <param name="series">
    /// Durable recurring policy.
    /// </param>
    void SetSeries(MaintenanceSeries series);
}
