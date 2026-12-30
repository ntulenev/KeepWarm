using KeepWarm.Abstractions.Ports;

namespace KeepWarm.Outbound;

/// <summary>
/// Shares the destination policy across validation and connection setup.
/// </summary>
internal interface INetworkPolicy : IPolicy, IConnector
{
}
