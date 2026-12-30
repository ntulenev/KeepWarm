using System.Collections.Immutable;

namespace KeepWarm.Transport;

/// <summary>
/// Scheduler coverage for the tracked part of the selected period.
/// </summary>
/// <param name="From">
/// Tracked start, clipped to retention and the selected range.
/// </param>
/// <param name="To">
/// Exclusive end.
/// </param>
/// <param name="Percentage">
/// Percentage of tracked time with monitoring.
/// </param>
/// <param name="Gaps">
/// Intersections with monitoring interruptions.
/// </param>
public sealed record MonitoringResponse(DateTimeOffset From, DateTimeOffset To,
    double Percentage, ImmutableArray<InterruptionResponse> Gaps);
