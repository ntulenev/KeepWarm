namespace KeepWarm.Models;

/// <summary>
/// A delivery state including states without a provider receipt.
/// </summary>
public sealed record RecordedOutcome
{
    /// <summary>
    /// Validates the external code.
    /// </summary>
    /// <param name="value">
    /// Code supplied by an adapter.
    /// </param>
    public RecordedOutcome(string? value)
    {
        Value = value != null && Known(value) ? value :
            throw new InvalidFieldException("recordedOutcome", "Unrecognized recorded outcome.");
    }

    /// <summary>
    /// Tests membership in the supported set.
    /// </summary>
    /// <param name="value">
    /// Candidate code.
    /// </param>
    internal static bool Known(string? value) =>
        value is "accepted" or "rejected" or "unknown" or "suppressed" or "pending";

    /// <summary>
    /// Stable spelling for storage and transport.
    /// </summary>
    public string Value { get; }
}
