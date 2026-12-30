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
    /// Reads the global publication switch.
    /// </summary>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    Task<bool> IsPublishedAsync(CancellationToken token);

    /// <summary>
    /// Persists and audits a change to public access.
    /// </summary>
    /// <param name="published">
    /// Whether visitors can see scheduled health.
    /// </param>
    /// <param name="actor">
    /// Responsible administrator.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    Task PublishAsync(bool published, AuditActor actor, CancellationToken token);
}
