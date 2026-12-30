namespace KeepWarm.Transport;

/// <summary>
/// Administrator request to change anonymous dashboard access.
/// </summary>
/// <param name="Published">
/// Explicit publication switch, required for updates.
/// </param>
public sealed record PublicationChange(bool? Published);
