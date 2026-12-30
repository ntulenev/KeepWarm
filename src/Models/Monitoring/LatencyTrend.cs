using System.Collections.Immutable;

namespace KeepWarm.Models;

/// <summary>
/// A comparison of recent scheduled successes to their rolling median.
/// </summary>
public sealed record LatencyTrend
{
    /// <summary>
    /// Stores an assessment independently of the measured HTTP outcome.
    /// </summary>
    /// <param name="latest">
    /// Latest eligible scheduled duration.
    /// </param>
    /// <param name="baseline">
    /// Median before the comparison window.
    /// </param>
    /// <param name="slow">
    /// Consecutive slow checks up to the configured threshold.
    /// </param>
    /// <param name="degraded">
    /// Whether the streak reached the threshold.
    /// </param>
    /// <param name="possibleColdStart">
    /// Whether an isolated spike followed a normal response.
    /// </param>
    private LatencyTrend(long? latest, double? baseline, int slow, bool degraded, bool possibleColdStart)
    {
        LatestMs = latest;
        BaselineMs = baseline;
        SlowCount = slow;
        Degraded = degraded;
        PossibleColdStart = possibleColdStart;
    }

    /// <summary>
    /// Compares new checks with earlier successes. A missing value breaks a streak.
    /// </summary>
    /// <param name="samples">
    /// Newest scheduled slot first, with null for an ineligible slot.
    /// </param>
    /// <param name="policy">
    /// Shared thresholds.
    /// </param>
    public static LatencyTrend Assess(ImmutableArray<long?> samples, RiskPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        if (samples.IsDefault || samples.Any(ms => ms < 0))
        {
            throw new ArgumentException("Expected non-negative durations.", nameof(samples));
        }
        var latest = samples.FirstOrDefault();
        var count = Math.Min(policy.SlowChecks, Math.Max(1, samples.Length - MIN_BASELINE));
        var earlier = samples.Skip(count).Where(ms => ms.HasValue)
            .Select(ms => ms!.Value).Take(BASELINE_SIZE).Order().ToArray();
        if (earlier.Length < MIN_BASELINE)
        {
            return new(latest, null, 0, false, false);
        }
        var lower = earlier[(earlier.Length - 1) / HALVES];
        var upper = earlier[earlier.Length / HALVES];
        var median = (lower + (double)upper) / HALVES;
        var slowLimit = Math.Max(median * SLOW_FACTOR, median + SLOW_DELTA_MS);
        var slow = samples.Take(count).TakeWhile(ms => ms >= slowLimit).Count();
        var spike = latest >= Math.Max(median * SPIKE_FACTOR, median + SPIKE_DELTA_MS)
            && samples[1] < slowLimit;
        return new(latest, median, slow, slow >= policy.SlowChecks, spike);
    }

    /// <summary>
    /// Latest eligible duration, or null when the last slot is ineligible.
    /// </summary>
    public long? LatestMs { get; }

    /// <summary>
    /// Previous median duration, once enough samples exist.
    /// </summary>
    public double? BaselineMs { get; }

    /// <summary>
    /// Consecutive slow successes, capped at the policy threshold.
    /// </summary>
    public int SlowCount { get; }

    /// <summary>
    /// Whether sustained slowness needs attention.
    /// </summary>
    public bool Degraded { get; }

    /// <summary>
    /// Whether the latest reading is an isolated spike.
    /// </summary>
    public bool PossibleColdStart { get; }

    /// <summary>
    /// Bound on recent slots read for one schedule.
    /// </summary>
    public const int LIMIT = 40;

    private const int HALVES = 2;
    private const int BASELINE_SIZE = 20;
    private const int MIN_BASELINE = 5;
    private const int SLOW_FACTOR = 2;
    private const int SLOW_DELTA_MS = 250;
    private const int SPIKE_FACTOR = 4;
    private const int SPIKE_DELTA_MS = 1000;
}
