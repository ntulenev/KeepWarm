using KeepWarm.Models;

namespace KeepWarm.Abstractions.Ports;

/// <summary>
/// Checks destinations without initiating network traffic.
/// </summary>
public interface IPolicy
{
    /// <summary>
    /// Applies scheme, origin and literal address restrictions.
    /// </summary>
    /// <param name="address">
    /// Parsed destination.
    /// </param>
    /// <returns>
    /// Whether the target can be configured.
    /// </returns>
    bool Allows(Uri address);
}
