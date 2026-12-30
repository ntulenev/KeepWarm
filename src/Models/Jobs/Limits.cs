namespace KeepWarm.Models;

/// <summary>
/// Startup bounds for execution and retention.
/// </summary>
public sealed record Limits
{
    /// <summary>
    /// Maximum number of configured jobs.
    /// </summary>
    public int Jobs { get; init; } = 100;
    /// <summary>
    /// Concurrent scheduled and manual calls combined.
    /// </summary>
    public int Workers { get; init; } = 8;

    /// <summary>
    /// Desired separation of equal-interval jobs in seconds. Zero disables staggering.
    /// </summary>
    public int StaggerSeconds { get; init; }
    /// <summary>
    /// Pending event capacity while durable storage is unavailable.
    /// </summary>
    public int History { get; init; } = 50_000;
    /// <summary>
    /// Maximum response bytes to drain.
    /// </summary>
    public int ResponseBytes { get; init; } = 8 * 1024 * 1024;
}
