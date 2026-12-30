namespace KeepWarm.Models;

/// <summary>
/// An HTTP address safe to include in retained history.
/// </summary>
public sealed record RedactedUrl
{
    /// <summary>
    /// Rejects query data, credentials and fragments.
    /// </summary>
    /// <param name="value">
    /// Stored display URL.
    /// </param>
    public RedactedUrl(string? value)
    {
        var target = new RequestTarget(value);
        Value = target.Address.Query.Length == 0 ? target.Safe :
            throw new InvalidFieldException("url", "Remove the query from the history URL.");
    }

    /// <summary>
    /// Display address without request data.
    /// </summary>
    public string Value { get; }
}
