using System.Collections.Immutable;

using KeepWarm.Models;

namespace KeepWarm.Abstractions.Application;

/// <summary>
/// Provides read-only access to retained observations and reporting.
/// </summary>
public interface IHistoryReader
{
    /// <summary>
    /// Current write and retention state.
    /// </summary>
    HistoryStatus Status { get; }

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
    /// Reads measurements and marks for the visible schedules.
    /// </summary>
    /// <param name="snapshot">
    /// Current schedules.
    /// </param>
    /// <param name="filter">
    /// Requested range and job selection.
    /// </param>
    /// <param name="comparable">
    /// Restrict job details to comparable revisions.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    Task<SummaryReport> ReportAsync(Snapshot snapshot, HistoryFilter filter, bool comparable,
        CancellationToken token);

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
