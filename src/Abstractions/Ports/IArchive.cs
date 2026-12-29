using System.Collections.Immutable;

using KeepWarm.Models;

namespace KeepWarm.Abstractions.Ports;

/// <summary>
/// PostgreSQL history data operations and aggregate queries.
/// </summary>
public interface IArchive
{
    /// <summary>
    /// Reads the global retention rule.
    /// </summary>
    /// <param name="token">
    /// Host cancellation.
    /// </param>
    /// <returns>
    /// Stored policy.
    /// </returns>
    Task<Retention> PolicyAsync(CancellationToken token);

    /// <summary>
    /// Persists a policy with an irreversible cutoff.
    /// </summary>
    /// <param name="days">
    /// Retained days.
    /// </param>
    /// <param name="expected">
    /// Current value.
    /// </param>
    /// <param name="boundary">
    /// Irreversible history cutoff in UTC.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    /// <returns>
    /// Committed rule.
    /// </returns>
    Task<Retention> ChangeAsync(int days, int expected, DateTimeOffset boundary, CancellationToken token);

    /// <summary>
    /// Estimates the scope of a retention reduction.
    /// </summary>
    /// <param name="before">
    /// Exclusive upper bound.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    /// <returns>
    /// Number of affected records.
    /// </returns>
    Task<long> CountAsync(DateTimeOffset before, CancellationToken token);

    /// <summary>
    /// Commits completed records once by event ID.
    /// </summary>
    /// <param name="batch">
    /// Redacted results.
    /// </param>
    /// <param name="token">
    /// Host cancellation.
    /// </param>
    /// <returns>
    /// Write completion.
    /// </returns>
    Task AppendAsync(IReadOnlyList<Run> batch, CancellationToken token);

    /// <summary>
    /// Prunes expired events in short transactions.
    /// </summary>
    /// <param name="before">
    /// Exclusive upper bound.
    /// </param>
    /// <param name="token">
    /// Host cancellation.
    /// </param>
    /// <returns>
    /// Deleted record count.
    /// </returns>
    Task<long> PurgeAsync(DateTimeOffset before, CancellationToken token);

    /// <summary>
    /// Reads a bounded page in descending order.
    /// </summary>
    /// <param name="filter">
    /// Time and cursor constraints.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    /// <returns>
    /// Up to one page and one continuation row.
    /// </returns>
    Task<ImmutableArray<Run>> PageAsync(HistoryFilter filter, CancellationToken token);

    /// <summary>
    /// Measures one selected window in the database.
    /// </summary>
    /// <param name="filter">
    /// Selected events.
    /// </param>
    /// <param name="cutoff">
    /// Global retention boundary.
    /// </param>
    /// <param name="jobs">
    /// Jobs requiring history marks.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    /// <returns>
    /// Measurements for the window.
    /// </returns>
    Task<Report> MeasureAsync(HistoryFilter filter, DateTimeOffset cutoff,
        IReadOnlyList<JobId> jobs, CancellationToken token);

    /// <summary>
    /// Recovers health for enabled and paused jobs.
    /// </summary>
    /// <param name="cutoff">
    /// Earliest retained time.
    /// </param>
    /// <param name="token">
    /// Host cancellation.
    /// </param>
    /// <returns>
    /// Current health by job.
    /// </returns>
    Task<ImmutableArray<Health>> RestoreAsync(DateTimeOffset cutoff, CancellationToken token);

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
    Task WindowAsync(PortalName portal, Maintenance? window, CancellationToken token);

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
    Task AlertsAsync(bool enabled, int threshold, CancellationToken token);

    /// <summary>
    /// Reserves one transition before attempting a webhook.
    /// </summary>
    /// <param name="token">
    /// Host cancellation.
    /// </param>
    /// <returns>
    /// Transition or null.
    /// </returns>
    Task<Notice?> ClaimAsync(CancellationToken token);

    /// <summary>
    /// Records the disposition of a reserved notification.
    /// </summary>
    /// <param name="id">
    /// Run identifier.
    /// </param>
    /// <param name="success">
    /// Delivery acknowledged.
    /// </param>
    /// <param name="token">
    /// Cancellation.
    /// </param>
    Task AcknowledgeAsync(RunId id, bool success, CancellationToken token);

    /// <summary>
    /// Verifies the configured catalogue can be queried.
    /// </summary>
    /// <param name="token">
    /// Probe deadline.
    /// </param>
    Task ProbeAsync(CancellationToken token);
}
