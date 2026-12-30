using System.Collections.Immutable;

using KeepWarm.Models;

namespace KeepWarm.Abstractions.Ports;

/// <summary>
/// Reserves one alert per uninterrupted set of missed slots.
/// </summary>
public interface IMissedAlertsStore
{
    /// <summary>
    /// Checks the optional global switch before reading any metrics.
    /// </summary>
    /// <param name="token">
    /// Host cancellation.
    /// </param>
    Task<bool> EnabledAsync(CancellationToken token);

    /// <summary>
    /// Atomically claims eligible jobs and records the portal batch.
    /// </summary>
    /// <param name="item">
    /// Message key and retention time.
    /// </param>
    /// <param name="portal">
    /// Affected portal.
    /// </param>
    /// <param name="events">
    /// Most recent skipped slots.
    /// </param>
    /// <param name="token">
    /// Host cancellation.
    /// </param>
    Task<ImmutableArray<JobId>> ClaimAsync(DeliveryEvent item, PortalName portal,
        IReadOnlyList<RunId> events, CancellationToken token);
}
