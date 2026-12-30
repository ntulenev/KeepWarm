namespace KeepWarm.Models;

/// <summary>
/// Counts completed scheduled checks for one job and one reporting hour.
/// </summary>
/// <param name="Job">
/// Current job.
/// </param>
/// <param name="Hour">
/// Zero-based index from the start of the report.
/// </param>
/// <param name="Sample">
/// Completed scheduled checks.
/// </param>
public sealed record UptimeBucket(
    JobId Job,
    int Hour,
    Uptime Sample)
{
    /// <summary>
    /// Position within the rolling day, oldest first.
    /// </summary>
    public int Hour { get; } = Hour is >= 0 and < PublishedDashboard.HOURS
        ? Hour : throw new ArgumentOutOfRangeException(nameof(Hour));
}
