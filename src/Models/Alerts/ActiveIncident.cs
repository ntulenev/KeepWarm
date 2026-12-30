namespace KeepWarm.Models;

/// <summary>
/// One unresolved incident and the evidence still retained for it.
/// </summary>
/// <param name="Job">
/// Current job identity.
/// </param>
/// <param name="Name">
/// Current operator label.
/// </param>
/// <param name="Portal">
/// Owning portal.
/// </param>
/// <param name="Opened">
/// Opening time while the opening is retained.
/// </param>
/// <param name="Opening">
/// Retained opening run.
/// </param>
/// <param name="Failed">
/// Last recorded failure time.
/// </param>
/// <param name="Failure">
/// Retained latest failure run.
/// </param>
/// <param name="Delivery">
/// Combined delivery outcome while the opening is retained.
/// </param>
public sealed record ActiveIncident(JobId Job, JobName Name, PortalName Portal,
    DateTimeOffset? Opened, RunId? Opening, DateTimeOffset Failed, RunId? Failure,
    RecordedOutcome? Delivery);
