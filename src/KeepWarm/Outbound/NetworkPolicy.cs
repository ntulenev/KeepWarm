using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

using Microsoft.Extensions.Options;

namespace KeepWarm.Outbound;

/// <summary>
/// Validates every resolution and connects directly to an approved address.
/// </summary>
internal sealed class NetworkPolicy : INetworkPolicy
{
    /// <summary>
    /// Reads deployment-specific exceptions.
    /// </summary>
    /// <param name="options">
    /// Network settings.
    /// </param>
    public NetworkPolicy(IOptions<NetworkOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var settings = options.Value;
        _selfHosts = settings.SelfHosts.Select(host => host.TrimEnd('.'))
            .ToFrozenSet(StringComparer.OrdinalIgnoreCase);
        _origins = settings.Origins
            .GroupBy(origin => origin.Address.TrimEnd('/'), StringComparer.OrdinalIgnoreCase)
            .ToFrozenDictionary(group => group.Key,
                group => group.First().Ranges.Select(IPNetwork.Parse).ToImmutableArray(),
                StringComparer.OrdinalIgnoreCase);
        _local = [.. NetworkInterface.GetAllNetworkInterfaces()
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Select(a => a.Address)];
    }

    /// <inheritdoc/>
    public bool Allows(Uri address)
    {
        var host = address.IdnHost.TrimEnd('.');
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)
            || host.Equals("metadata.google.internal", StringComparison.OrdinalIgnoreCase)
            || _selfHosts.Contains(host)
            || (address.Scheme != Uri.UriSchemeHttps && !_origins.ContainsKey(address.GetLeftPart(UriPartial.Authority))))
        {
            return false;
        }

        return !IPAddress.TryParse(host, out var ip) || Approved(address, ip);
    }

    /// <inheritdoc/>
    public async ValueTask<Stream> OpenAsync(SocketsHttpConnectionContext context,
        CancellationToken token)
    {
        var uri = context.InitialRequestMessage.RequestUri!;
        if (!Allows(uri))
        {
            throw new PolicyException();
        }

        var addresses = await Dns.GetHostAddressesAsync(uri.IdnHost, token);
        if (addresses.Length == 0 || !addresses.All(ip => Approved(uri, ip)))
        {
            throw new PolicyException();
        }

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
        try
        {
            await socket.ConnectAsync(addresses, uri.Port, token);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private bool Approved(Uri uri, IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6)
        {
            ip = ip.MapToIPv4();
        }

        if (IPAddress.IsLoopback(ip) || _local.Contains(ip)
            || _denied.Any(range => range.Contains(ip)))
        {
            return false;
        }

        if (_private.Any(range => range.Contains(ip)))
        {
            return _origins.TryGetValue(uri.GetLeftPart(UriPartial.Authority), out var ranges)
                && ranges.Any(range => range.Contains(ip));
        }

        return ip.AddressFamily == AddressFamily.InterNetwork || _global.Contains(ip);
    }

    private readonly HashSet<IPAddress> _local;
    private readonly FrozenSet<string> _selfHosts;
    private readonly FrozenDictionary<string, ImmutableArray<IPNetwork>> _origins;
    private static readonly IPNetwork _global = IPNetwork.Parse("2000::/3");
    private static readonly IPNetwork[] _private = [.. new[]
    {
        "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "fc00::/7"
    }.Select(IPNetwork.Parse)];
    private static readonly IPNetwork[] _denied = [.. new[]
    {
        "0.0.0.0/8", "100.64.0.0/10", "169.254.0.0/16", "168.63.129.16/32",
        "192.0.0.0/24", "192.0.2.0/24", "192.88.99.0/24", "198.18.0.0/15",
        "198.51.100.0/24", "203.0.113.0/24", "224.0.0.0/3",
        "2001::/23", "2001:db8::/32", "2002::/16", "fd00:ec2::254/128"
    }.Select(IPNetwork.Parse)];
}
