namespace KeepWarm.Models;

/// <summary>
/// A supported HTTP verb.
/// </summary>
public sealed record RequestVerb
{
    /// <summary>
    /// Validates the external code.
    /// </summary>
    /// <param name="value">
    /// Code supplied by an adapter.
    /// </param>
    public RequestVerb(string? value)
    {
        Value = value != null && Known(value) ? value :
            throw new InvalidFieldException("method", "Unrecognized request verb.");
    }

    /// <summary>
    /// Tests membership in the supported set.
    /// </summary>
    /// <param name="value">
    /// Candidate code.
    /// </param>
    internal static bool Known(string? value) =>
        value is "GET" or "POST" or "PUT" or "DELETE";

    /// <summary>
    /// Stable spelling for storage and transport.
    /// </summary>
    public string Value { get; }
}
