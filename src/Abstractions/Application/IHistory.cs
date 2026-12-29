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
    Task<(long Count, DateTimeOffset Cutoff)> PreviewAsync(int days, CancellationToken token);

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
    Task<Retention> SetAsync(int days, int expected, bool confirmed, CancellationToken token);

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
}
