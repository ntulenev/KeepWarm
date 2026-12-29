using System.Net;
using System.Net.Mail;

using Microsoft.Extensions.Options;

namespace KeepWarm.Outbound;

/// <summary>
/// Sends each incident or summary independently to every configured destination.
/// </summary>
/// <param name="clients">
/// Restricted HTTP transport.
/// </param>
/// <param name="webhook">
/// Private webhook settings.
/// </param>
/// <param name="messaging">
/// Private Telegram and email settings.
/// </param>
internal sealed class Delivery(IHttpClientFactory clients, IOptions<WebhookOptions> webhook,
    IOptions<MessagingOptions> messaging) : IDelivery
{
    /// <summary>
    /// Whether there is at least one recipient.
    /// </summary>
    public bool Configured => webhook.Value.Endpoint != null || messaging.Value.Configured;

    /// <summary>
    /// Sends one redacted message and aggregates channel acknowledgements.
    /// </summary>
    /// <param name="text">
    /// Plain text for human recipients.
    /// </param>
    /// <param name="payload">
    /// Webhook envelope.
    /// </param>
    /// <param name="key">
    /// Stable event or reporting period key.
    /// </param>
    /// <param name="token">
    /// Host cancellation.
    /// </param>
    /// <returns>
    /// Whether every configured channel succeeded.
    /// </returns>
    public async Task<bool> SendAsync(string text, object payload, string key, CancellationToken token)
    {
        var settings = messaging.Value;
        var sends = new List<Task<bool>>();
        if (webhook.Value.Endpoint is { } endpoint)
        {
            sends.Add(TryAsync(ct => PostAsync(endpoint, payload, key, ct), token));
        }

        if (settings.TelegramToken != null)
        {
            var url = new Uri($"https://api.telegram.org/bot{settings.TelegramToken}/sendMessage");
            sends.Add(TryAsync(ct => PostAsync(url, new { chat_id = settings.ChatId, text }, null, ct), token));
        }

        if (settings.SmtpHost != null)
        {
            sends.Add(TryAsync(ct => EmailAsync(settings, text, ct), token));
        }

        return sends.Count > 0 && (await Task.WhenAll(sends)).All(sent => sent);
    }

    private static async Task<bool> TryAsync(Func<CancellationToken, Task<bool>> send, CancellationToken token)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(_deadline);
        try
        {
            return await send(limit.Token);
        }
        catch (Exception) when (!token.IsCancellationRequested)
        {
            return false;
        }
    }

    private async Task<bool> PostAsync(Uri endpoint, object payload, string? key, CancellationToken token)
    {
        using var client = clients.CreateClient(Executor.CLIENT);
        using var message = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = JsonContent.Create(payload)
        };
        if (key != null)
        {
            message.Headers.Add("Idempotency-Key", key);
        }

        using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, token);
        return response.IsSuccessStatusCode;
    }

    private static async Task<bool> EmailAsync(MessagingOptions settings, string text, CancellationToken token)
    {
        using var relay = new SmtpClient(settings.SmtpHost!, settings.Port) { EnableSsl = true };
        if (settings.User != null)
        {
            relay.Credentials = new NetworkCredential(settings.User, settings.Password);
        }

        using var mail = new MailMessage(settings.From!, settings.To!, "KeepWarm monitoring", text);
        await relay.SendMailAsync(mail, token);
        return true;
    }

    private static readonly TimeSpan _deadline = TimeSpan.FromSeconds(10);
}
