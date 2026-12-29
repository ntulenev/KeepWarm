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
    /// <param name="starts">
    /// Optional start.
    /// </param>
    /// <param name="ends">
    /// End or null to cancel.
    /// </param>
    /// <param name="token">
    /// Cancellation.
    /// </param>
    /// <param name="actor">
    /// Responsible account or system task.
    /// </param>
    /// <param name="durationMinutes">
    /// Optional length measured from acceptance on the server.
    /// </param>
    Task MaintainAsync(PortalName portal, DateTimeOffset? starts, DateTimeOffset? ends,
        CancellationToken token, string actor = "system", int? durationMinutes = null);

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
    /// <param name="enabled">
    /// Enable delivery.
    /// </param>
    /// <param name="threshold">
    /// Failure limit.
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
