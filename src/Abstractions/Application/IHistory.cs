using System.Collections.Immutable;

using KeepWarm.Models;

namespace KeepWarm.Abstractions.Application;

/// <summary>
/// Queries retained history and administers its shared lifetime.
/// </summary>
public interface IHistory
{
    /// <summary>
    /// Current write and retention state.
    /// </summary>
    HistoryStatus Status { get; }

    /// <summary>
    /// Counts rows that a policy change would expire.
    /// </summary>
    /// <param name="days">
    /// New duration.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    /// <returns>
    /// Estimated affected rows and UTC boundary.
    /// </returns>
    Task<(long Count, DateTimeOffset Cutoff)> PreviewAsync(RetentionDays days, CancellationToken token);

    /// <summary>
    /// Changes the retention period.
    /// </summary>
    /// <param name="days">
    /// New duration.
    /// </param>
    /// <param name="expected">
    /// Existing duration.
    /// </param>
    /// <param name="confirmed">
    /// Whether to acknowledge irreversible deletion.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    /// <returns>
    /// Applied policy.
    /// </returns>
    /// <param name="actor">
    /// Responsible account or system task.
    /// </param>
    Task<Retention> SetAsync(RetentionDays days, RetentionDays expected, bool confirmed, AuditActor actor, CancellationToken token);

    /// <summary>
    /// Loads history, enforcing the global retention boundary.
    /// </summary>
    /// <param name="filter">
    /// Selection criteria.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    /// <returns>
    /// Matching page.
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
    /// <returns>
    /// Recent events for the visible jobs.
    /// </returns>
    Task<JobActivity> ActivityAsync(HistoryFilter filter, IReadOnlyList<JobId> jobs,
        CancellationToken token);

    /// <summary>
    /// Reads the selected page and totals for the portal and time range.
    /// </summary>
    /// <param name="filter">
    /// Selected events.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    /// <returns>
    /// Page and context from the same snapshot.
    /// </returns>
    Task<HistoryPage> BrowseAsync(HistoryFilter filter, CancellationToken token);

    /// <summary>
    /// Loads the chart, measurements and per-job marks.
    /// </summary>
    /// <param name="filter">
    /// Selection criteria.
    /// </param>
    /// <param name="jobs">
    /// Visible job identifiers.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    /// <returns>
    /// Aggregate report.
    /// </returns>
    Task<Report> ReportAsync(HistoryFilter filter, IReadOnlyList<JobId> jobs, CancellationToken token);

    /// <summary>
    /// Checks PostgreSQL connectivity with a short deadline.
    /// </summary>
    /// <param name="token">
    /// Probe cancellation.
    /// </param>
    /// <returns>
    /// Whether storage can be queried.
    /// </returns>
    Task<bool> AvailableAsync(CancellationToken token);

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
}
