using System.Collections.Immutable;

using KeepWarm.Models;

namespace KeepWarm.Abstractions.Ports;

/// <summary>
/// Redacted history storage, retention and aggregate queries.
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
    /// Reads retained gaps and the writer recovery state at startup.
    /// </summary>
    /// <param name="cutoff">
    /// Inclusive retention boundary.
    /// </param>
    /// <param name="token">
    /// Host cancellation.
    /// </param>
    Task<HistoryLoss> LossAsync(DateTimeOffset cutoff, CancellationToken token);

    /// <summary>
    /// Durably replaces the bounded loss checkpoint.
    /// </summary>
    /// <param name="loss">
    /// Current writer recovery state and lost windows.
    /// </param>
    /// <param name="token">
    /// Host cancellation.
    /// </param>
    Task SaveLossAsync(HistoryLoss loss, CancellationToken token);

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
    /// <param name="actor">
    /// Responsible account or system task.
    /// </param>
    Task<Retention> ChangeAsync(RetentionDays days, RetentionDays expected, DateTimeOffset boundary, AuditActor actor, CancellationToken token);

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
    /// Reads exact counts and latency statistics only.
    /// </summary>
    /// <param name="filter">
    /// Selected events.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    /// <returns>
    /// Counts and latencies for the window.
    /// </returns>
    Task<RunTotals> TotalsAsync(HistoryFilter filter, CancellationToken token);

    /// <summary>
    /// Reads one set of availability and latency measurements per portal.
    /// </summary>
    /// <param name="filter">
    /// Range and optional event filters.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    /// <returns>
    /// Statistics by portal name.
    /// </returns>
    Task<IReadOnlyDictionary<PortalName, Statistics>> PortalsAsync(HistoryFilter filter,
        CancellationToken token);

    /// <summary>
    /// Loads only per-job activity for the catalogue.
    /// </summary>
    /// <param name="filter">
    /// Selected events.
    /// </param>
    /// <param name="jobs">
    /// Visible jobs.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    /// <param name="cutoff">
    /// Retention floor for current health, independent of the selected window.
    /// </param>
    /// <returns>
    /// Recent events for the visible jobs.
    /// </returns>
    Task<JobActivity> ActivityAsync(HistoryFilter filter,
        IReadOnlyList<JobId> jobs,
        CancellationToken token, DateTimeOffset? cutoff = null);

    /// <summary>
    /// Reads the selected page and totals for the portal and time range.
    /// </summary>
    /// <param name="filter">
    /// Selected events.
    /// </param>
    /// <param name="cutoff">
    /// Earliest retained time.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    /// <returns>
    /// Page and context from the same snapshot.
    /// </returns>
    Task<HistoryPage> BrowseAsync(HistoryFilter filter, DateTimeOffset cutoff, CancellationToken token);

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
    /// Verifies the configured catalogue can be queried.
    /// </summary>
    /// <param name="token">
    /// Probe deadline.
    /// </param>
    Task ProbeAsync(CancellationToken token);

    /// <summary>
    /// Reads incident counts and transitions in one period.
    /// </summary>
    /// <param name="filter">
    /// Retained history selection.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    /// <returns>
    /// Failure and delivery totals.
    /// </returns>
    Task<IncidentSummary> IncidentsAsync(HistoryFilter filter, CancellationToken token);

    /// <summary>
    /// Reads a bounded incident and delivery timeline.
    /// </summary>
    /// <param name="filter">
    /// Requested job, portal and time range.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    Task<Timeline> TimelineAsync(HistoryFilter filter, CancellationToken token);

    /// <summary>
    /// Aggregates the last day of completed scheduled attempts by job and hour.
    /// </summary>
    /// <param name="until">
    /// Exclusive end of the rolling day.
    /// </param>
    /// <param name="cutoff">
    /// Retention boundary for health evidence.
    /// </param>
    /// <param name="jobs">
    /// Current jobs.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    Task<UptimeReport> UptimeAsync(DateTimeOffset until, DateTimeOffset cutoff,
        IReadOnlyList<JobId> jobs, CancellationToken token);
}
