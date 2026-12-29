using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;
using KeepWarm.Outbound;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Xunit;

namespace KeepWarm.Tests;

internal sealed class FixturePolicy : IPolicy, IConnector
{
    public bool Allows(Uri address) =>
        address.Scheme == "http" && address.Host == "127.0.0.1";

    public async ValueTask<Stream> OpenAsync(SocketsHttpConnectionContext context,
        CancellationToken token)
    {
        if (!Allows(context.InitialRequestMessage.RequestUri!))
            throw new InvalidOperationException();
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
        await socket.ConnectAsync(IPAddress.Loopback, context.DnsEndPoint.Port, token);
        return new NetworkStream(socket, true);
    }
}
