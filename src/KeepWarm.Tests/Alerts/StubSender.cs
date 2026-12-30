using KeepWarm.Models;
using KeepWarm.Outbound;

namespace KeepWarm.Tests;

internal sealed class StubSender(DeliveryChannel channel,
    Func<DeliveryMessage, CancellationToken, Task<bool>> send) : IChannelSender
{
    public Task<bool> SendAsync(DeliveryMessage message, CancellationToken token) =>
        send(message, token);

    public DeliveryChannel Channel => channel;

    public bool Configured => true;
}
