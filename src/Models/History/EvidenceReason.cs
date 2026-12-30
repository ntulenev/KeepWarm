namespace KeepWarm.Models;

/// <summary>
/// A recorded reason for a failed or skipped slot.
/// </summary>
public sealed record EvidenceReason
{
    /// <summary>
    /// Validates the external code.
    /// </summary>
    /// <param name="value">
    /// Code supplied by an adapter.
    /// </param>
    public EvidenceReason(string? value)
    {
        Value = value != null && Known(value) ? value :
            throw new InvalidFieldException("evidenceReason", "Unrecognized evidence reason.");
    }

    /// <summary>
    /// Tests membership in the supported set.
    /// </summary>
    /// <param name="value">
    /// Candidate code.
    /// </param>
    internal static bool Known(string? value) =>
        RunError.Known(value) || SkipReason.Known(value);

    /// <summary>
    /// Stable spelling for storage and transport.
    /// </summary>
    public string Value { get; }
}
