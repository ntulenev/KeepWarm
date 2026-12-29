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
    Task WindowAsync(PortalName portal, Maintenance? window, CancellationToken token, string actor = "system");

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
    /// <param name="enabled">
    /// Enable alerts.
    /// </param>
    /// <param name="threshold">
    /// Incident threshold.
    /// </param>
    /// <param name="token">
    /// Cancellation.
    /// </param>
    /// <param name="daily">
    /// Optional daily digest toggle.
    /// </param>
    /// <param name="weekly">
    /// Optional weekly digest toggle.
    /// </param>
    /// <param name="actor">
    /// Responsible account or system task.
    /// </param>
    /// <param name="missed">
    /// Optional notification for consecutive missed slots.
    /// </param>
    Task AlertsAsync(bool enabled, int threshold, CancellationToken token,
        bool? daily = null, bool? weekly = null, string actor = "system", bool? missed = null);
}
