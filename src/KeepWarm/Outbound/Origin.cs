using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;
using Microsoft.Extensions.Options;

namespace KeepWarm.Outbound;

/// <summary>
/// One exact HTTP or private origin exception.
/// </summary>
internal sealed class Origin
{
    /// <summary>
    /// Scheme, hostname and optional port.
    /// </summary>
    public string Address { get; set; } = "";

    /// <summary>
    /// Allowed private CIDRs for the origin.
    /// </summary>
    public string[] Ranges { get; set; } = [];

    /// <summary>
    /// Checks canonical origin format and network syntax.
    /// </summary>
    /// <returns>
    /// Whether this rule is valid.
    /// </returns>
    internal bool Valid() => Uri.TryCreate(Address, UriKind.Absolute, out var uri)
        && uri.Scheme is "http" or "https" && uri.UserInfo.Length == 0
        && uri.GetLeftPart(UriPartial.Authority).Equals(Address.TrimEnd('/'),
            StringComparison.OrdinalIgnoreCase)
        && Ranges.All(range => IPNetwork.TryParse(range, out _));
}
