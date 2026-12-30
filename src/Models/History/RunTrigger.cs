namespace KeepWarm.Models;

/// <summary>
/// Selects manual or scheduled requests.
/// </summary>
public sealed record RunTrigger
{
    /// <summary>
    /// Validates the external code.
    /// </summary>
    /// <param name="value">
    /// Code supplied by an adapter.
    /// </param>
    public RunTrigger(string? value)
    {
        Value = value != null && Known(value) ? value :
            throw new InvalidFieldException("trigger", "Unrecognized run trigger.");
    }

    /// <summary>
    /// Tests membership in the supported set.
    /// </summary>
    /// <param name="value">
    /// Candidate code.
    /// </param>
    internal static bool Known(string? value) =>
        value is "manual" or "scheduled";

    /// <summary>
    /// Stable spelling for storage and transport.
    /// </summary>
    public string Value { get; }
}
