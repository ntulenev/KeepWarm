using System.Collections.Immutable;

namespace KeepWarm.Models;

/// <summary>
/// Recovered retained job state.
/// </summary>
/// <param name="Job">
/// Schedule identifier.
/// </param>
/// <param name="Latest">
/// Last completed request.
/// </param>
/// <param name="Success">
/// Last known success.
/// </param>
/// <param name="Failure">
/// Last known failure.
/// </param>
/// <param name="Streak">
/// Consecutive retained failures.
/// </param>
public sealed record Health(
    JobId Job,
    Run? Latest,
    DateTimeOffset? Success,
    DateTimeOffset? Failure,
    int Streak);
