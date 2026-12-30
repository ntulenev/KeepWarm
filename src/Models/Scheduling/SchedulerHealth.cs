namespace KeepWarm.Models;

/// <summary>
/// Health of the current scheduling process and its recent dispatches.
/// </summary>
/// <param name="Responsive">
/// Whether the scheduler is ticking and all work is within its deadline.
/// </param>
/// <param name="Active">
/// Number of claims in flight.
/// </param>
/// <param name="Stalled">
/// Claims past the timeout and grace period.
/// </param>
/// <param name="Overdue">
/// Schedules more than five seconds overdue.
/// </param>
/// <param name="Missed">
/// Recent unexpected skipped slots.
/// </param>
/// <param name="PeakDelayMs">
/// Largest recent scheduled dispatch delay in milliseconds.
/// </param>
public sealed record SchedulerHealth(
    bool Responsive,
    int Active,
    int Stalled,
    int Overdue,
    int Missed,
    long PeakDelayMs)
{
    /// <summary>
    /// Inspects live claims and the recent bounded event tail.
    /// </summary>
    /// <param name="snapshot">
    /// Current catalogue and clock.
    /// </param>
    /// <returns>
    /// Current health and five-minute observations.
    /// </returns>
    public static SchedulerHealth Inspect(Snapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var now = snapshot.Now;
        var active = snapshot.Jobs.Where(j => j.Active != null).ToArray();
        var stalled = active.Count(j => now - j.Active!.Start > TimeSpan.FromSeconds(j.Active.Timeout.Seconds) + _grace);
        var overdue = snapshot.Jobs.Count(j => now - j.Next > _grace);
        var recent = snapshot.Runs.Where(r => r.Time >= now - _window);
        var missed = recent.Count(r => r.Skip?.Value is "capacity" or "delayed" or "busy");
        var delay = recent.Where(r => r.Start != null && r.Due != null)
            .Select(r => (long)(r.Start!.Value - r.Due!.Value).TotalMilliseconds)
            .DefaultIfEmpty().Max();
        return new(now - snapshot.Heartbeat < _grace && stalled == 0 && overdue == 0,
            active.Length, stalled, overdue, missed, Math.Max(0, delay));
    }

    private static readonly TimeSpan _grace = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan _window = TimeSpan.FromMinutes(5);
}
