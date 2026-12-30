using KeepWarm.Models;

using Microsoft.Extensions.Options;

namespace KeepWarm.Outbound;

/// <summary>
/// Delivers a notification using the configured webhook.
/// </summary>
/// <param name="clients">
/// Restricted HTTP transport.
/// </param>
/// <param name="settings">
/// Validated destination settings.
/// </param>
internal sealed class WebhookSender(IHttpClientFactory clients, IOptions<WebhookOptions> settings) : IChannelSender
{
    /// <inheritdoc/>
    public DeliveryChannel Channel => DeliveryChannel.Webhook;

    /// <inheritdoc/>
    public bool Configured => settings.Value.Endpoint != null;

    /// <inheritdoc/>
    public async Task<bool> SendAsync(DeliveryMessage message, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, settings.Value.Endpoint)
        {
            Content = JsonContent.Create(message.Webhook)
        };
        request.Headers.Add("Idempotency-Key", message.Item.Key.Value);
        using var client = clients.CreateClient(Executor.CLIENT);
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        return response.IsSuccessStatusCode;
    }
}
