using KeepWarm.Models;

namespace KeepWarm.Transport;

/// <summary>
/// Identifies the occurrence and the policy that was previewed.
/// </summary>
/// <param name="Portal">
/// Existing portal label.
/// </param>
/// <param name="Revision">
/// Current version.
/// </param>
/// <param name="Start">
/// Expected start including its UTC offset.
/// </param>
public sealed record SeriesSkip(string? Portal, long Revision, DateTimeOffset Start)
{
    /// <summary>
    /// Validates an explicit selection including the default portal.
    /// </summary>
    public PortalName Target() => PortalName.Filter(Portal) ??
        throw new InvalidFieldException("portal", "Choose a portal.");
}
