namespace KeepWarm.Models;

/// <summary>
/// Identifies the latest retained label for a job within one portal.
/// </summary>
/// <param name="Id">
/// Stable schedule identifier, retained after removal.
/// </param>
/// <param name="Name">
/// Display name recorded at the time of the run.
/// </param>
/// <param name="Portal">
/// Portal recorded at the time of the run.
/// </param>
public sealed record HistoryChoice(
    JobId Id,
    JobName Name,
    PortalName Portal);
