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
}
