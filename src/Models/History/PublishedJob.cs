using System.Collections.Immutable;

namespace KeepWarm.Models;

/// <summary>
/// Public job label, current status and measured uptime.
/// </summary>
/// <param name="Name">
/// Public job label.
/// </param>
/// <param name="Portal">
/// Current portal.
/// </param>
/// <param name="Status">
/// Current schedule health without private diagnostics.
/// </param>
/// <param name="Uptime">
/// Completed scheduled checks for the full day.
/// </param>
/// <param name="Chart">
/// Hourly samples, oldest first.
/// </param>
public sealed record PublishedJob(
    JobName Name,
    PortalName Portal,
    PublicStatus Status,
    Uptime Uptime,
    ImmutableArray<Uptime> Chart)
{
    /// <summary>
    /// Service name approved for publication.
    /// </summary>
    public JobName Name { get; } = Name ?? throw new ArgumentNullException(nameof(Name));

    /// <summary>
    /// Current scheduled health.
    /// </summary>
    public PublicStatus Status { get; } = Status ?? throw new ArgumentNullException(nameof(Status));

    /// <summary>
    /// Weighted total of the hourly observations.
    /// </summary>
    public Uptime Uptime { get; } = Validate(Uptime, Chart);

    /// <summary>
    /// Complete rolling day, including hours with no samples.
    /// </summary>
    public ImmutableArray<Uptime> Chart { get; } = Chart;

    /// <summary>
    /// Only the timing of the next announced maintenance.
    /// </summary>
    public MaintenanceNotice? Maintenance { get; init; }

    private static Uptime Validate(Uptime total, ImmutableArray<Uptime> samples)
    {
        if (samples.IsDefault || samples.Length != PublishedDashboard.HOURS ||
            samples.Aggregate(new Uptime(), (sum, hour) => sum.Combine(hour)) != total)
        {
            throw new ArgumentException("Supply 24 hourly samples matching the total.", nameof(samples));
        }

        return total;
    }
}
