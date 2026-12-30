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
    DeliveryKind Kind,
    DateTimeOffset Time)
{
    /// <summary>
    /// Only incident transitions enter the incident outbox.
    /// </summary>
    public DeliveryKind Kind { get; } = Kind == DeliveryKind.Opened || Kind == DeliveryKind.Recovered
        ? Kind : throw new InvalidFieldException("kind", "Expected an incident transition.");
}
