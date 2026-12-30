namespace KeepWarm.Models;

/// <summary>
/// The incident state at the time the timeline was read.
/// </summary>
public sealed record TimelineState
{
    /// <summary>
    /// Validates the external code.
    /// </summary>
    /// <param name="value">
    /// Code supplied by an adapter.
    /// </param>
    public TimelineState(string? value)
    {
        Value = value != null && Known(value) ? value :
            throw new InvalidFieldException("timelineState", "Unrecognized timeline state.");
    }

    /// <summary>
    /// Tests membership in the supported set.
    /// </summary>
    /// <param name="value">
    /// Candidate code.
    /// </param>
    internal static bool Known(string? value) =>
        value is "open" or "removed" or "superseded" or "inactive" or "recovered" or
            "historical" or "delivery";

    /// <summary>
    /// Stable spelling for storage and transport.
    /// </summary>
    public string Value { get; }
}
