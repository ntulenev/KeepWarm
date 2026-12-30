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
    Run Latest,
    DateTimeOffset? Success,
    DateTimeOffset? Failure,
    ImmutableArray<long> FailureTicks)
{
    /// <summary>
    /// Schedule that owns all of the retained evidence.
    /// </summary>
    public JobId Job { get; } = Job;

    /// <summary>
    /// Most recent successful or failed attempt.
    /// </summary>
    public Run Latest { get; } = Latest;

    /// <summary>
    /// Last retained success, if any.
    /// </summary>
    public DateTimeOffset? Success { get; } = Success;

    /// <summary>
    /// Last retained failure, if any.
    /// </summary>
    public DateTimeOffset? Failure { get; } = Failure;

    /// <summary>
    /// Ordered times of consecutive failures after the most recent success.
    /// </summary>
    public ImmutableArray<long> FailureTicks { get; } =
        Validate(Job, Latest, Success, Failure, FailureTicks);

    private static ImmutableArray<long> Validate(JobId job, Run latest,
        DateTimeOffset? success, DateTimeOffset? failure, ImmutableArray<long> ticks)
    {
        if (latest == null || latest.JobId != job || ticks.IsDefault ||
            success > latest.Time || failure > latest.Time)
        {
            throw new ArgumentException("Incompatible retained evidence.", nameof(latest));
        }

        var valid = latest.Outcome.Value switch
        {
            RunOutcome.SUCCESS => success == latest.Time && ticks.IsEmpty,
            RunOutcome.FAILURE => failure == latest.Time && !ticks.IsEmpty &&
                ticks[^1] == latest.Time.UtcTicks,
            _ => false
        };
        if (!valid)
        {
            throw new ArgumentException("Outcome and streak disagree.", nameof(latest));
        }

        // Storage orders tied timestamps by event ID before extracting the streak.
        var previous = success?.UtcTicks ?? DateTimeOffset.MinValue.UtcTicks;
        foreach (var tick in ticks)
        {
            if (tick < previous)
            {
                throw new ArgumentException("Unordered failure history.", nameof(ticks));
            }
            previous = tick;
        }
        return ticks;
    }
}
