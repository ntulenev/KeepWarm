namespace KeepWarm.Outbound;

/// <summary>
/// Deployment exceptions for approved exact origins.
/// </summary>
internal sealed class NetworkOptions
{
    /// <summary>
    /// Exact origins with optional allowed private network ranges.
    /// </summary>
    public Origin[] Origins { get; set; } = [];

    /// <summary>
    /// Public hostnames of this installation, including reverse proxy aliases.
    /// </summary>
    public string[] SelfHosts { get; set; } = [];
}
