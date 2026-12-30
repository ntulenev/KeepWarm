namespace KeepWarm.Models;

/// <summary>
/// Fraction of successful completed scheduled attempts. Zero attempts means no data.
/// </summary>
public readonly record struct Uptime
{
    /// <summary>
    /// Validates the counts before computing a percentage.
    /// </summary>
    /// <param name="successes">
    /// Successful scheduled attempts.
    /// </param>
    /// <param name="attempts">
    /// All successful and failed scheduled attempts.
    /// </param>
    public Uptime(int successes, int attempts)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(attempts);
        ArgumentOutOfRangeException.ThrowIfNegative(successes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(successes, attempts);
        Successes = successes;
        Attempts = attempts;
    }

    /// <summary>
    /// Adds samples by their counts so busy hours have the appropriate weight.
    /// </summary>
    /// <param name="sample">
    /// Additional completed checks.
    /// </param>
    public Uptime Combine(Uptime sample) =>
        new(checked(Successes + sample.Successes), checked(Attempts + sample.Attempts));

    /// <summary>
    /// Successful checks.
    /// </summary>
    public int Successes { get; }

    /// <summary>
    /// All completed checks.
    /// </summary>
    public int Attempts { get; }

    /// <summary>
    /// Percentage rounded to two decimals, or no value for an unobserved period.
    /// </summary>
    public double? Percentage => Attempts == 0 ? null :
        Math.Round(PERCENT * Successes / Attempts, PRECISION);

    private const double PERCENT = 100;
    private const int PRECISION = 2;
}
