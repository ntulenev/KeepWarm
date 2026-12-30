namespace KeepWarm.Transport;

/// <summary>
/// A single monitoring interruption without target or request details.
/// </summary>
/// <param name="From">
/// Inclusive start.
/// </param>
/// <param name="To">
/// Exclusive end.
/// </param>
/// <param name="Estimated">
/// Whether the interruption was inferred from a missing heartbeat.
/// </param>
public sealed record InterruptionResponse(DateTimeOffset From, DateTimeOffset To, bool Estimated);
