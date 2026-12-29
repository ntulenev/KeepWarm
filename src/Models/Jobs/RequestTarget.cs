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
        if (string.IsNullOrWhiteSpace(url) || url.Length > MAX_LENGTH
            || !Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https") || uri.Host.Length == 0
            || uri.Port == 0 || !uri.IsWellFormedOriginalString()
            || uri.UserInfo.Length != 0 || url.Contains('#')
            || url.Split('/')[AUTHORITY].Contains('@'))
        {
            throw new InvalidFieldException("url", "Use an absolute HTTP(S) URL without credentials or fragments.");
        }

        Address = uri;
    }

    /// <summary>
    /// Destination for execution and authenticated editing only.
    /// </summary>
    public Uri Address { get; }

    /// <summary>
    /// Display destination without query data.
    /// </summary>
    public string Safe => Address.GetLeftPart(UriPartial.Path);

    private const int MAX_LENGTH = 2048;
    private const int AUTHORITY = 2;
}
