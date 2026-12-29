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
public sealed record JobSpec(
    JobName Name,
    Purpose Description,
    RequestTarget Target,
    ScheduleInterval Interval,
    RequestTimeout Timeout,
    bool Enabled,
    Payload Payload,
    string Portal = PortalName.Default);
