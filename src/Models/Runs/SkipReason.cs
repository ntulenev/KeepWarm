namespace KeepWarm.Models;

/// <summary>
/// The scheduler decision that prevented a request.
/// </summary>
public sealed record SkipReason
{
    /// <summary>
    /// Validates the external code.
    /// </summary>
    /// <param name="value">
    /// Code supplied by an adapter.
    /// </param>
    public SkipReason(string? value)
    {
        Value = value != null && Known(value) ? value :
            throw new InvalidFieldException("skipReason", "Unrecognized skip reason.");
    }

    /// <summary>
    /// Tests membership in the supported set.
    /// </summary>
    /// <param name="value">
    /// Candidate code.
    /// </param>
    internal static bool Known(string? value) =>
        value is "capacity" or "busy" or "delayed" or "maintenance";

    /// <summary>
    /// Stable spelling for storage and transport.
    /// </summary>
    public string Value { get; }
}
