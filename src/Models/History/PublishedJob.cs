using System.Collections.Immutable;

namespace KeepWarm.Models;

/// <summary>
/// Public job label, current status and measured uptime.
/// </summary>
/// <param name="Name">
/// Public job label.
/// </param>
/// <param name="Portal">
/// Current portal.
/// </param>
/// <param name="Status">
/// Current schedule health without private diagnostics.
/// </param>
/// <param name="Uptime">
/// Completed scheduled checks for the full day.
/// </param>
/// <param name="Chart">
/// Hourly samples, oldest first.
/// </param>
public sealed record PublishedJob(
    JobName Name,
    PortalName Portal,
    PublicStatus Status,
    Uptime Uptime,
    ImmutableArray<Uptime> Chart);
