using System.Net;
using System.Net.Sockets;

using KeepWarm.Abstractions.Ports;
using KeepWarm.Outbound;

namespace KeepWarm.Tests;

internal sealed class FixturePolicy : IPolicy, IConnector
{
    public bool Allows(Uri address) =>
        address.Scheme == "http" && address.Host == "127.0.0.1";

    public async ValueTask<Stream> OpenAsync(SocketsHttpConnectionContext context,
        CancellationToken token)
    {
        if (!Allows(context.InitialRequestMessage.RequestUri!))
        {
            throw new InvalidOperationException();
        }

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
        await socket.ConnectAsync(IPAddress.Loopback, context.DnsEndPoint.Port, token);
        return new NetworkStream(socket, true);
    }
}
