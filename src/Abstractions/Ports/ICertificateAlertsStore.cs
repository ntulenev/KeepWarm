using System.Collections.Immutable;

using KeepWarm.Models;

namespace KeepWarm.Abstractions.Ports;

/// <summary>
/// Retained certificate observations and durable reminder reservations.
/// </summary>
public interface ICertificateAlertsStore
{
    /// <summary>
    /// Finds new threshold crossings outside paused jobs and maintenance windows.
    /// </summary>
    /// <param name="state">
    /// Current schedules, maintenance and inspection time.
    /// </param>
    /// <param name="token">
    /// Inspection cancellation.
    /// </param>
    Task<ImmutableArray<CertificateAlert>> DueAsync(Snapshot state, CancellationToken token);

    /// <summary>
    /// Reserves the reminder only if the observation and settings still match.
    /// </summary>
    /// <param name="alert">
    /// Evaluated reminder.
    /// </param>
    /// <param name="token">
    /// Reservation cancellation.
    /// </param>
    Task<bool> ClaimAsync(CertificateAlert alert, CancellationToken token);
}
