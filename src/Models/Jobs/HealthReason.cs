namespace KeepWarm.Models;

/// <summary>
/// A reason derived from operating conditions or retained evidence.
/// </summary>
public sealed record HealthReason
{
    /// <summary>
    /// Validates the external code.
    /// </summary>
    /// <param name="value">
    /// Code supplied by an adapter.
    /// </param>
    public HealthReason(string? value)
    {
        Value = value != null && Known(value) ? value :
            throw new InvalidFieldException("healthReason", "Unrecognized health reason.");
    }

    /// <summary>
    /// Tests membership in the supported set.
    /// </summary>
    /// <param name="value">
    /// Candidate code.
    /// </param>
    internal static bool Known(string? value) =>
        EvidenceReason.Known(value) || RunOutcome.Known(value) ||
        value is "history" or "gap" or "waiting";

    /// <summary>
    /// Stable spelling for storage and transport.
    /// </summary>
    public string Value { get; }
}
