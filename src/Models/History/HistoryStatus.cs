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
/// <param name="Loss">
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
    HistoryLoss Loss,
    bool WriteFailed,
    DateTimeOffset? LastCleanup,
    long Deleted,
    bool CleanupFailed,
    double LagSeconds)
{
    /// <summary>
    /// Cumulative drops, including outages that have recovered.
    /// </summary>
    public long Dropped => Loss.Count;

    /// <summary>
    /// Shared scheduler observations across host restarts.
    /// </summary>
    public MonitoringLog? Monitoring { get; init; }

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
    public bool WriterHealthy => !WriteFailed && !Loss.Recovering && LagSeconds < MAX_LAG_SECONDS;

    /// <summary>
    /// Classifies retention, pending writes and lost data separately.
    /// </summary>
    /// <param name="now">
    /// Current instant.
    /// </param>
    /// <param name="from">
    /// Requested start.
    /// </param>
    /// <param name="to">
    /// Exclusive report boundary, or the current instant.
    /// </param>
    public ReportCoverage Coverage(DateTimeOffset now, DateTimeOffset from, DateTimeOffset? to = null)
    {
        var cutoff = Policy.Cutoff(now);
        var start = Policy.Coverage > cutoff ? Policy.Coverage : cutoff;
        var lower = from > cutoff ? from : cutoff;
        var end = to ?? now;
        var missing = lower < end && Loss.Gaps.Any(gap => gap.Last >= lower && gap.First < end);
        return new(start, start > from, Pending, missing || WriteFailed, LagSeconds >= MAX_LAG_SECONDS)
        {
            Monitoring = Monitoring?.Measure(lower, end < now ? end : now, now)
        };
    }

    private const int MAX_LAG_SECONDS = 60;
    private static readonly TimeSpan _cleanupLimit = TimeSpan.FromMinutes(75);
}
