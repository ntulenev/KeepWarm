using System.Collections.Immutable;

namespace KeepWarm.Models;

/// <summary>
/// Immutable work handed off to one worker.
/// </summary>
/// <param name="Id">
/// Unique claim.
/// </param>
/// <param name="Job">
/// Settings at dispatch.
/// </param>
/// <param name="Due">
/// Scheduled slot or null for manual dispatch.
/// </param>
/// <param name="Start">
/// UTC claim time.
/// </param>
public sealed record Attempt(
    RunId Id,
    Definition Job,
    DateTimeOffset? Due,
    DateTimeOffset Start);
