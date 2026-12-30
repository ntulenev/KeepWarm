using KeepWarm.Models;

namespace KeepWarm.Abstractions.Application;

/// <summary>
/// Applies portal maintenance and incident rules.
/// </summary>
public interface IPortalSettings
{
    /// <summary>
    /// Restores the existing windows before the scheduler starts.
    /// </summary>
    /// <param name="token">
    /// Host cancellation.
    /// </param>
    Task InitializeAsync(CancellationToken token);

    /// <summary>
    /// Whether the host has a private delivery endpoint.
    /// </summary>
    bool Configured { get; }

    /// <summary>
    /// Applies a timed suppression window to a portal.
    /// </summary>
    /// <param name="portal">
    /// Group label.
    /// </param>
    /// <param name="plan">
    /// Absolute or relative window, or cancellation.
    /// </param>
    /// <param name="actor">
    /// Responsible account or system task.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    Task MaintainAsync(PortalName portal, MaintenancePlan plan, AuditActor actor, CancellationToken token);

    /// <summary>
    /// Reads incident settings.
    /// </summary>
    /// <param name="token">
    /// Cancellation.
    /// </param>
    /// <returns>
    /// Policy and counts.
    /// </returns>
    Task<AlertRule> AlertsAsync(CancellationToken token);

    /// <summary>
    /// Applies the shared incident rule.
    /// </summary>
    /// <param name="preferences">
    /// Validated switches and threshold.
    /// </param>
    /// <param name="actor">
    /// Responsible account or system task.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    Task AlertsAsync(AlertPreferences preferences, AuditActor actor, CancellationToken token);

    /// <summary>
    /// Whether anonymous visitors may access current schedule health.
    /// </summary>
    DashboardPublication Publication { get; }

    /// <summary>
    /// Persists and audits a change to public access.
    /// </summary>
    /// <param name="publication">
    /// Validated publication policy with explicit service labels.
    /// </param>
    /// <param name="actor">
    /// Responsible administrator.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    Task PublishAsync(DashboardPublication publication, AuditActor actor, CancellationToken token);

    /// <summary>
    /// Replaces a portal's recurring maintenance rule.
    /// </summary>
    /// <param name="series">
    /// Next committed version.
    /// </param>
    /// <param name="actor">
    /// Account responsible for the change.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    Task SaveSeriesAsync(MaintenanceSeries series, AuditActor actor, CancellationToken token);

    /// <summary>
    /// Skips the explicitly reviewed next start.
    /// </summary>
    /// <param name="portal">
    /// Current portal.
    /// </param>
    /// <param name="revision">
    /// Version displayed to the operator.
    /// </param>
    /// <param name="start">
    /// Displayed start in UTC.
    /// </param>
    /// <param name="actor">
    /// Responsible account.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    Task SkipNextAsync(PortalName portal, Revision revision, DateTimeOffset start, AuditActor actor, CancellationToken token);

    /// <summary>
    /// Reads the shared certificate and latency thresholds.
    /// </summary>
    /// <param name="token">
    /// Cancellation.
    /// </param>
    Task<RiskPolicy> RisksAsync(CancellationToken token);

    /// <summary>
    /// Saves the next policy revision and the responsible account atomically.
    /// </summary>
    /// <param name="policy">
    /// Validated thresholds.
    /// </param>
    /// <param name="actor">
    /// Responsible account.
    /// </param>
    /// <param name="token">
    /// Cancellation.
    /// </param>
    Task SaveRisksAsync(RiskPolicy policy, AuditActor actor, CancellationToken token);
}
