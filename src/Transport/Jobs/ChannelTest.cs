namespace KeepWarm.Transport;

/// <summary>
/// Explicit operator confirmation of a single synthetic notification.
/// </summary>
/// <param name="Channel">
/// Configured type selected by the administrator.
/// </param>
/// <param name="Confirmed">
/// True after the operator confirms the send.
/// </param>
public sealed record ChannelTest(string? Channel, bool Confirmed);
