namespace KeepWarm.Models;

/// <summary>
/// Versioned durable state of a job.
/// </summary>
/// <param name="Id">
/// Stable job identifier.
/// </param>
/// <param name="Revision">
/// Committed version.
/// </param>
/// <param name="Spec">
/// Validated configuration.
/// </param>
public sealed record Definition(
    JobId Id,
    Revision Revision,
    JobSpec Spec);
