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
