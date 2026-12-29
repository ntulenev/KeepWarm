namespace KeepWarm.Models;

/// <summary>
/// Write and cleanup diagnostics.
/// </summary>
/// <param name="Policy">
/// Current global retention.
/// </param>
/// <param name="Pending">
/// Records waiting to commit.
/// </param>
/// <param name="Dropped">
/// Events dropped when the buffer was full.
/// </param>
/// <param name="WriteFailed">
/// Whether the last write failed.
/// </param>
/// <param name="LastCleanup">
/// Last completed purge.
/// </param>
/// <param name="Deleted">
/// Rows removed on that pass.
/// </param>
/// <param name="CleanupFailed">
/// Whether cleanup needs to retry.
/// </param>
/// <param name="LagSeconds">
/// Age of the oldest event in the current write batch.
/// </param>
public sealed record HistoryStatus(
    Retention Policy,
    int Pending,
    long Dropped,
    bool WriteFailed,
    DateTimeOffset? LastCleanup,
    long Deleted,
    bool CleanupFailed,
    double LagSeconds)
{
    /// <summary>
    /// Determines whether cleanup and the metric writer are healthy.
    /// </summary>
    /// <param name="now">
    /// Current UTC instant.
    /// </param>
    /// <returns>
    /// True while both background operations are current.
    /// </returns>
    public bool Operational(DateTimeOffset now) =>
        !CleanupFailed && now - LastCleanup < _cleanupLimit && WriterHealthy;

    /// <summary>
    /// Indicates that metric writes are timely and complete.
    /// </summary>
    public bool WriterHealthy => !WriteFailed && Dropped == 0 && LagSeconds < MAX_LAG_SECONDS;

    /// <summary>
    /// Classifies retention, pending writes and lost data separately.
    /// </summary>
    /// <param name="now">
    /// Current instant.
    /// </param>
    /// <param name="from">
    /// Requested start.
    /// </param>
    public ReportCoverage Coverage(DateTimeOffset now, DateTimeOffset from)
    {
        var cutoff = Policy.Cutoff(now);
        var start = Policy.Coverage > cutoff ? Policy.Coverage : cutoff;
        return new(start, start > from, Pending, Dropped > 0 || WriteFailed, LagSeconds >= MAX_LAG_SECONDS);
    }

    private const int MAX_LAG_SECONDS = 60;
    private static readonly TimeSpan _cleanupLimit = TimeSpan.FromMinutes(75);
}
