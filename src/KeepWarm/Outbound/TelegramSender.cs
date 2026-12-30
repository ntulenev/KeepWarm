using KeepWarm.Models;

using Microsoft.Extensions.Options;

namespace KeepWarm.Outbound;

/// <summary>
/// Delivers a notification using Telegram.
/// </summary>
/// <param name="clients">
/// Restricted HTTP transport.
/// </param>
/// <param name="settings">
/// Validated destination settings.
/// </param>
internal sealed class TelegramSender(IHttpClientFactory clients, IOptions<MessagingOptions> settings) : IChannelSender
{
    /// <inheritdoc/>
    public DeliveryChannel Channel => DeliveryChannel.Telegram;

    /// <inheritdoc/>
    public bool Configured => settings.Value.TelegramToken != null;

    /// <inheritdoc/>
    public async Task<bool> SendAsync(DeliveryMessage message, CancellationToken token)
    {
        var options = settings.Value;
        using var request = new HttpRequestMessage(HttpMethod.Post,
            new Uri($"https://api.telegram.org/bot{options.TelegramToken}/sendMessage"))
        {
            Content = JsonContent.Create(new { chat_id = options.ChatId, text = message.Text })
        };
        using var client = clients.CreateClient(Executor.CLIENT);
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        return response.IsSuccessStatusCode;
    }
}
