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
/// <param name="FailureTicks">
/// UTC ticks of retained failures after the last success, oldest first.
/// </param>
public sealed record Health(
    JobId Job,
    Run? Latest,
    DateTimeOffset? Success,
    DateTimeOffset? Failure,
    ImmutableArray<long> FailureTicks);
