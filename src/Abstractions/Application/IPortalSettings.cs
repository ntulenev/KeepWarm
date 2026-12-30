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
}
