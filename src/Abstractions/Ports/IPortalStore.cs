using System.Collections.Immutable;

using KeepWarm.Models;

namespace KeepWarm.Abstractions.Ports;

/// <summary>
/// Stores portal maintenance and incident policy.
/// </summary>
public interface IPortalStore
{
    /// <summary>
    /// Loads persisted maintenance windows.
    /// </summary>
    /// <param name="token">
    /// Cancellation.
    /// </param>
    /// <returns>
    /// Stored portal windows.
    /// </returns>
    Task<ImmutableArray<Maintenance>> WindowsAsync(CancellationToken token);

    /// <summary>
    /// Stores one maintenance window.
    /// </summary>
    /// <param name="portal">
    /// Name.
    /// </param>
    /// <param name="window">
    /// Bounds or null to clear.
    /// </param>
    /// <param name="token">
    /// Cancellation.
    /// </param>
    /// <param name="actor">
    /// Responsible account or system task.
    /// </param>
    Task WindowAsync(PortalName portal, Maintenance? window, AuditActor actor, CancellationToken token);

    /// <summary>
    /// Reads alert configuration and counts.
    /// </summary>
    /// <param name="token">
    /// Cancellation.
    /// </param>
    /// <returns>
    /// Current policy.
    /// </returns>
    Task<AlertRule> AlertsAsync(CancellationToken token);

    /// <summary>
    /// Changes the alert policy.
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
    /// Reads the publication switch and approved labels together.
    /// </summary>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    Task<DashboardPublication> PublicationAsync(CancellationToken token);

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
    /// Restores all portal recurrences including disabled rules.
    /// </summary>
    /// <param name="token">
    /// Startup cancellation.
    /// </param>
    Task<ImmutableArray<MaintenanceSeries>> SeriesAsync(CancellationToken token);

    /// <summary>
    /// Persists and audits one revision-checked rule.
    /// </summary>
    /// <param name="series">
    /// Replacement rule with its next revision.
    /// </param>
    /// <param name="actor">
    /// Account responsible for the change.
    /// </param>
    /// <param name="token">
    /// Storage cancellation.
    /// </param>
    Task SaveSeriesAsync(MaintenanceSeries series, AuditActor actor, CancellationToken token);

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
