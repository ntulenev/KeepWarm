using System.Collections.Immutable;

namespace KeepWarm.Models;

/// <summary>
/// Consistent live schedule and health at the snapshot cutoff.
/// </summary>
/// <param name="Job">
/// Current settings.
/// </param>
/// <param name="Next">
/// Next aligned slot.
/// </param>
/// <param name="Active">
/// Current claim.
/// </param>
/// <param name="Latest">
/// Last completed attempt.
/// </param>
/// <param name="Success">
/// Last success.
/// </param>
/// <param name="Failure">
/// Last failure.
/// </param>
/// <param name="Streak">
/// Consecutive failures.
/// </param>
public sealed record JobView(
    Definition Job,
    DateTimeOffset? Next,
    Run? Active,
    Run? Latest,
    DateTimeOffset? Success,
    DateTimeOffset? Failure,
    int Streak);
