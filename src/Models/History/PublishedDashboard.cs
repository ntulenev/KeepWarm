using System.Collections.Immutable;

namespace KeepWarm.Models;

/// <summary>
/// Read-only report shared with anonymous visitors.
/// </summary>
/// <param name="AsOf">
/// End of the rolling day.
/// </param>
/// <param name="Jobs">
/// Public entries for current jobs.
/// </param>
/// <param name="IncompleteHours">
/// Hourly coverage warnings without internal diagnostics.
/// </param>
public sealed record PublishedDashboard(
    DateTimeOffset AsOf,
    ImmutableArray<PublishedJob> Jobs,
    ImmutableArray<bool> IncompleteHours)
{
    /// <summary>
    /// Validated immutable public entries.
    /// </summary>
    public ImmutableArray<PublishedJob> Jobs { get; } = !Jobs.IsDefault && Jobs.All(j => j != null) ? Jobs :
        throw new ArgumentException("Supply public entries.", nameof(Jobs));

    /// <summary>
    /// One completeness flag for each hour.
    /// </summary>
    public ImmutableArray<bool> IncompleteHours { get; } =
        !IncompleteHours.IsDefault && IncompleteHours.Length == HOURS ? IncompleteHours :
        throw new ArgumentException("Supply one flag per hour.", nameof(IncompleteHours));

    /// <summary>
    /// Number of one-hour intervals in the report.
    /// </summary>
    public const int HOURS = 24;
}
