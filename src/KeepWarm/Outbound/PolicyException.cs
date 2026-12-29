using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;
using Microsoft.Extensions.Options;

namespace KeepWarm.Outbound;

/// <summary>
/// Indicates a connection blocked before socket creation.
/// </summary>
internal sealed class PolicyException : Exception;
