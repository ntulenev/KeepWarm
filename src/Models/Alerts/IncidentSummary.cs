namespace KeepWarm.Models;

/// <summary>
/// Failure and recovery totals from retained observations.
/// </summary>
/// <param name="AffectedJobs">
/// Number of distinct jobs with failures.
/// </param>
/// <param name="Failures">
/// Failed attempts.
/// </param>
/// <param name="Recoveries">
/// Successful attempts following a failure.
/// </param>
/// <param name="AlertsOpened">
/// Incident opening notifications created.
/// </param>
/// <param name="AlertsRecovered">
/// Incident recovery notifications created.
/// </param>
/// <param name="Unconfirmed">
/// Attempted notifications without confirmation.
/// </param>
/// <param name="LastFailure">
/// Time of the latest failure.
/// </param>
public sealed record IncidentSummary(
    int AffectedJobs,
    int Failures,
    int Recoveries,
    int AlertsOpened,
    int AlertsRecovered,
    int Unconfirmed,
    DateTimeOffset? LastFailure);
