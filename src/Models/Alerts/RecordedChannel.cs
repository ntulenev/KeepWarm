namespace KeepWarm.Models;

/// <summary>
/// A delivery channel or a legacy aggregate.
/// </summary>
public sealed record RecordedChannel
{
    /// <summary>
    /// Validates the external code.
    /// </summary>
    /// <param name="value">
    /// Code supplied by an adapter.
    /// </param>
    public RecordedChannel(string? value)
    {
        Value = value != null && Known(value) ? value :
            throw new InvalidFieldException("recordedChannel", "Unrecognized recorded channel.");
    }

    /// <summary>
    /// Tests membership in the supported set.
    /// </summary>
    /// <param name="value">
    /// Candidate code.
    /// </param>
    internal static bool Known(string? value) =>
        value is "webhook" or "telegram" or "smtp" or "combined" or "outbox";

    /// <summary>
    /// Stable spelling for storage and transport.
    /// </summary>
    public string Value { get; }
}
