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
    double LagSeconds);
