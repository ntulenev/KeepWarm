using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;
using Microsoft.Extensions.Options;

namespace KeepWarm.Outbound;

/// <summary>
/// Opens a socket only after validating the resolved addresses.
/// </summary>
internal interface IConnector
{
    /// <summary>
    /// Connects the handler to a permitted endpoint.
    /// </summary>
    /// <param name="context">
    /// HTTP connection request.
    /// </param>
    /// <param name="token">
    /// Shared deadline.
    /// </param>
    /// <returns>
    /// Connected network stream.
    /// </returns>
    ValueTask<Stream> OpenAsync(SocketsHttpConnectionContext context, CancellationToken token);
}
