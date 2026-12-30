using System.Collections.Immutable;

namespace KeepWarm.Models;

/// <summary>
/// Counts for the entire selection and its newest notifications.
/// </summary>
/// <param name="Total">
/// Number of matched events.
/// </param>
/// <param name="Opened">
/// Incident openings.
/// </param>
/// <param name="Recovered">
/// Incident recoveries.
/// </param>
/// <param name="Items">
/// Newest events first.
/// </param>
public sealed record Timeline(
    long Total,
    long Opened,
    long Recovered,
    ImmutableArray<TimelineEntry> Items)
{
    /// <summary>
    /// Live incidents in scope regardless of the selected history range.
    /// </summary>
    public ImmutableArray<ActiveIncident> Active { get; init; } = [];
}
