namespace KeepWarm.Outbound;

/// <summary>
/// Private delivery endpoint and optional console origin.
/// </summary>
internal sealed class WebhookOptions
{
    /// <summary>
    /// HTTPS destination kept outside the database.
    /// </summary>
    public Uri? Endpoint { get; set; }

    /// <summary>
    /// Optional public origin for history links.
    /// </summary>
    public Uri? ConsoleOrigin { get; set; }

    /// <summary>
    /// Checks both addresses without exposing their values.
    /// </summary>
    /// <returns>
    /// Whether both values are usable.
    /// </returns>
    internal bool Valid() => (Endpoint == null || Secure(Endpoint)) &&
        (ConsoleOrigin == null || (Secure(ConsoleOrigin) && ConsoleOrigin.PathAndQuery == "/"));

    private static bool Secure(Uri address) => address.IsAbsoluteUri &&
        address.Scheme == Uri.UriSchemeHttps && address.UserInfo.Length == 0 &&
        address.Fragment.Length == 0;
}
