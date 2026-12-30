using KeepWarm.Models;

namespace KeepWarm.Abstractions.Ports;

/// <summary>
/// Reads an atomic view of the running schedules.
/// </summary>
public interface IRegistryView
{
    /// <summary>
    /// Reads a consistent catalogue and history snapshot.
    /// </summary>
    /// <returns>
    /// Point-in-time view.
    /// </returns>
    Snapshot Read();
}
