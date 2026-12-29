namespace KeepWarm.Models;

/// <summary>
/// Startup bounds for execution and retention.
/// </summary>
public sealed class Limits
{
    /// <summary>
    /// Maximum number of configured jobs.
    /// </summary>
    public int Jobs { get; set; } = 100;
    /// <summary>
    /// Concurrent scheduled and manual calls combined.
    /// </summary>
    public int Workers { get; set; } = 8;

    /// <summary>
    /// Desired separation of equal-interval jobs in seconds. Zero disables staggering.
    /// </summary>
    public int StaggerSeconds { get; set; }
    /// <summary>
    /// Pending event capacity while durable storage is unavailable.
    /// </summary>
    public int History { get; set; } = 50_000;
    /// <summary>
    /// Maximum response bytes to drain.
    /// </summary>
    public int ResponseBytes { get; set; } = 8 * 1024 * 1024;
}
