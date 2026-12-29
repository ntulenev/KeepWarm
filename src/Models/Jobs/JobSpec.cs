namespace KeepWarm.Models;

/// <summary>
/// Complete immutable job configuration.
/// </summary>
/// <param name="Name">
/// Operator label.
/// </param>
/// <param name="Description">
/// Why the request runs.
/// </param>
/// <param name="Target">
/// Validated HTTP endpoint.
/// </param>
/// <param name="Interval">
/// Fixed repeat period.
/// </param>
/// <param name="Timeout">
/// Total deadline.
/// </param>
/// <param name="Enabled">
/// Whether to dispatch on schedule.
/// </param>
/// <param name="Payload">
/// Method and optional request body.
/// </param>
/// <param name="Portal">
/// Portal label.
/// </param>
/// <param name="Checks">
/// Optional assertions and retry policy.
/// </param>
public sealed record JobSpec(
    JobName Name,
    Purpose Description,
    RequestTarget Target,
    ScheduleInterval Interval,
    RequestTimeout Timeout,
    bool Enabled,
    Payload Payload,
    PortalName Portal = default,
    ResponseChecks? Checks = null)
{
    /// <summary>
    /// Validated checks with safe defaults.
    /// </summary>
    public ResponseChecks Checks { get; } = Checks?.Retries > 0 && Payload.Method != "GET"
        ? throw new InvalidFieldException("retries", "Only GET jobs can retry.")
        : Checks ?? new();
}
