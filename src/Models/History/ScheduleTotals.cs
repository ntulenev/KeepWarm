namespace KeepWarm.Models;

/// <summary>
/// Outcomes of recorded scheduled slots excluding maintenance skips.
/// </summary>
/// <param name="Attempted">
/// Finished scheduled attempts including cancellations.
/// </param>
/// <param name="Succeeded">
/// Scheduled attempts that passed all response checks.
/// </param>
/// <param name="Missed">
/// Unexpected skips due to capacity, an overlapping call or a late tick.
/// </param>
public sealed record ScheduleTotals(int Attempted, int Succeeded, int Missed)
{
    /// <summary>
    /// Nonnegative number of attempts.
    /// </summary>
    public int Attempted { get; } = Nonnegative(Attempted);

    /// <summary>
    /// Successful attempts cannot exceed all attempts.
    /// </summary>
    public int Succeeded { get; } = Succeeded <= Attempted ? Nonnegative(Succeeded) :
        throw new ArgumentOutOfRangeException(nameof(Succeeded));

    /// <summary>
    /// Unexpected skips within the supported slot count.
    /// </summary>
    public int Missed { get; } = Missed <= int.MaxValue - Nonnegative(Attempted) ? Nonnegative(Missed) :
        throw new ArgumentOutOfRangeException(nameof(Missed));

    private static int Nonnegative(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        return count;
    }

    /// <summary>
    /// Number of eligible slots with a recorded outcome.
    /// </summary>
    public int Eligible => Attempted + Missed;

    /// <summary>
    /// Percentage of eligible slots that started a request.
    /// </summary>
    public double? ExecutionRate => Rate(Attempted);

    /// <summary>
    /// Percentage of eligible slots that passed the check.
    /// </summary>
    public double? SuccessRate => Rate(Succeeded);

    private double? Rate(int count) =>
        Eligible == 0 ? null : Math.Round(PERCENT * count / Eligible, 1);

    private const double PERCENT = 100;
}
