using System.Collections.Immutable;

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
/// <param name="Cause">
/// Shutdown, restart or heartbeat evidence.
/// </param>
/// <param name="Affected">
/// Jobs possibly due during this gap, or null without evidence.
/// </param>
public sealed record InterruptionResponse(DateTimeOffset From, DateTimeOffset To,
    bool Estimated, string Cause, ImmutableArray<GapJobResponse>? Affected);
