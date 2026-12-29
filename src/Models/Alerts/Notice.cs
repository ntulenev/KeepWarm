namespace KeepWarm.Models;

/// <summary>
/// One redacted transition reserved for delivery.
/// </summary>
/// <param name="EventId">
/// Associated run.
/// </param>
/// <param name="JobId">
/// Affected job.
/// </param>
/// <param name="Portal">
/// Group at dispatch.
/// </param>
/// <param name="Kind">
/// Opening or recovery.
/// </param>
/// <param name="Time">
/// Completion timestamp.
/// </param>
public sealed record Notice(
    RunId EventId,
    JobId JobId,
    PortalName Portal,
    string Kind,
    DateTimeOffset Time);
