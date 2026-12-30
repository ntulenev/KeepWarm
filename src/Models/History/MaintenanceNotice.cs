namespace KeepWarm.Models;

/// <summary>
/// Timing of an announced maintenance window, without internal portal data.
/// </summary>
/// <param name="Starts">
/// Inclusive UTC start.
/// </param>
/// <param name="Ends">
/// Exclusive UTC end.
/// </param>
public sealed record MaintenanceNotice(DateTimeOffset Starts, DateTimeOffset Ends)
{
    /// <summary>
    /// Start of the public interval.
    /// </summary>
    public DateTimeOffset Starts { get; } = Starts;

    /// <summary>
    /// End of the public interval.
    /// </summary>
    public DateTimeOffset Ends { get; } = Ends > Starts ? Ends : throw new ArgumentOutOfRangeException(nameof(Ends));
}
