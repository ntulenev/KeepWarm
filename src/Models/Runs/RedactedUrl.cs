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
        var target = RequestTarget.Parse(value, MAX_ESCAPED_LENGTH);
        Value = target.Query.Length == 0 ? target.GetLeftPart(UriPartial.Path) :
            throw new InvalidFieldException("url", "Remove the query from the history URL.");
    }

    /// <summary>
    /// Removes the query from an already validated destination.
    /// </summary>
    /// <param name="address">
    /// Original request address.
    /// </param>
    internal RedactedUrl(Uri address)
    {
        Value = address.GetLeftPart(UriPartial.Path);
    }

    /// <summary>
    /// Display address without request data.
    /// </summary>
    public string Value { get; }

    // One UTF-16 code unit needs at most three UTF-8 bytes and three characters per escaped byte.
    private const int ESCAPED_CHARS_PER_UNIT = 3 * 3;
    private const int MAX_ESCAPED_LENGTH = (RequestTarget.MAX_LENGTH * ESCAPED_CHARS_PER_UNIT) + 1;
}
