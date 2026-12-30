namespace KeepWarm.Models;

/// <summary>
/// Absolute, credential-free HTTP destination.
/// </summary>
public sealed record RequestTarget
{
    /// <summary>
    /// Parses the exact target without resolving its hostname.
    /// </summary>
    /// <param name="url">
    /// Untrusted URL.
    /// </param>
    public RequestTarget(string? url)
    {
        Address = Parse(url, MAX_LENGTH);
        Display = new RedactedUrl(Address);
    }

    /// <summary>
    /// Checks an input or its escaped representation against its own size limit.
    /// </summary>
    /// <param name="url">
    /// Address to validate.
    /// </param>
    /// <param name="limit">
    /// Maximum length of this representation.
    /// </param>
    internal static Uri Parse(string? url, int limit)
    {
        if (string.IsNullOrWhiteSpace(url) || url.Length > limit
            || !Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https") || uri.Host.Length == 0
            || uri.Port == 0 || !uri.IsWellFormedOriginalString()
            || uri.UserInfo.Length != 0 || url.Contains('#')
            || url.Split('/')[AUTHORITY].Contains('@'))
        {
            throw new InvalidFieldException("url", "Use an absolute HTTP(S) URL without credentials or fragments.");
        }

        return uri;
    }

    /// <summary>
    /// Destination for execution and authenticated editing only.
    /// </summary>
    public Uri Address { get; }

    /// <summary>
    /// Display destination without query data.
    /// </summary>
    public string Safe => Display.Value;

    /// <summary>
    /// Canonical query-free address shared by claims and skips.
    /// </summary>
    internal RedactedUrl Display { get; }

    /// <summary>
    /// Maximum URL length before escaping.
    /// </summary>
    internal const int MAX_LENGTH = 2048;
    private const int AUTHORITY = 2;
}
