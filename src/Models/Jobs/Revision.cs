namespace KeepWarm.Models;

/// <summary>
/// Identifies a committed version of a schedule.
/// </summary>
/// <param name="Value">
/// Monotonically increasing version.
/// </param>
public readonly record struct Revision(
    long Value)
{
    /// <summary>
    /// Derives the next committed revision, starting at one for creation.
    /// </summary>
    /// <param name="previous">
    /// Reviewed revision or absent for creation.
    /// </param>
    public static Revision Next(Revision? previous)
    {
        if (previous is { Value: <= 0 or long.MaxValue })
        {
            throw new InvalidFieldException("revision", "Choose a revision that can advance.");
        }
        return new((previous?.Value ?? 0) + 1);
    }

    /// <summary>
    /// Validated identifier value.
    /// </summary>
    public long Value { get; } = Value > 0 ? Value :
        throw new InvalidFieldException("revision", "Use a positive revision.");
}
