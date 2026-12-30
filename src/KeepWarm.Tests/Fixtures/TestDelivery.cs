using KeepWarm.Abstractions.Ports;
using KeepWarm.Outbound;

using Microsoft.Extensions.Options;

namespace KeepWarm.Tests;

internal static class TestDelivery
{
    internal static IDelivery Create(IHttpClientFactory clients, IOptions<WebhookOptions> webhook,
        IOptions<MessagingOptions> messaging, IReceipts receipts, TimeProvider clock) =>
        new Delivery([new WebhookSender(clients, webhook), new TelegramSender(clients, messaging),
            new SmtpSender(messaging)], receipts, clock);
}
