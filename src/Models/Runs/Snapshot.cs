using System.Collections.Immutable;

namespace KeepWarm.Models;

/// <summary>
/// Shared process snapshot for dashboard and history.
/// </summary>
/// <param name="Instance">
/// Unique process identifier.
/// </param>
/// <param name="Started">
/// Startup time.
/// </param>
/// <param name="Now">
/// Exclusive UTC cutoff.
/// </param>
/// <param name="Heartbeat">
/// Last scheduler tick.
/// </param>
/// <param name="Coverage">
/// Beginning of reliable coverage.
/// </param>
/// <param name="Jobs">
/// Current catalogue.
/// </param>
/// <param name="Runs">
/// Retained events.
/// </param>
/// <param name="Windows">
/// Portal maintenance windows.
/// </param>
public sealed record Snapshot(
    InstanceId Instance,
    DateTimeOffset Started,
    DateTimeOffset Now,
    DateTimeOffset Heartbeat,
    DateTimeOffset Coverage,
    ImmutableArray<JobView> Jobs,
    ImmutableArray<Run> Runs,
    ImmutableArray<Maintenance> Windows = default);
