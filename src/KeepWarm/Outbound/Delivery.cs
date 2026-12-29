using System.Net;
using System.Net.Mail;

using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;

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
/// <param name="receipts">
/// Durable channel reservations.
/// </param>
internal sealed class Delivery(IHttpClientFactory clients, IOptions<WebhookOptions> webhook,
    IOptions<MessagingOptions> messaging, IReceipts receipts) : IDelivery
{
    /// <inheritdoc/>
    public bool Configured => Channels.Length != 0;

    /// <inheritdoc/>
    public string[] Channels =>
    [
        .. webhook.Value.Endpoint == null ? Array.Empty<string>() : [WEBHOOK],
        .. messaging.Value.TelegramToken == null ? Array.Empty<string>() : [TELEGRAM],
        .. messaging.Value.SmtpHost == null ? Array.Empty<string>() : [SMTP]
    ];

    /// <inheritdoc/>
    public async Task<string> TestAsync(string channel, CancellationToken token)
    {
        if (!Channels.Contains(channel, StringComparer.Ordinal))
        {
            throw new InvalidFieldException("channel", "Choose a configured channel.");
        }

        var item = new DeliveryEvent(Guid.NewGuid().ToString(), "test", DateTimeOffset.UtcNow);
        await receipts.ReserveAsync(item, [channel], token);
        const string message = "KeepWarm channel test. No incident or job was changed.";
        return await DeliverAsync(channel, item.Key, message,
            new { kind = item.Kind, message, eventId = item.Key, item.Time }, token);
    }

    /// <inheritdoc/>
    public async Task<bool> SendAsync(string text, object payload, DeliveryEvent item, CancellationToken token)
    {
        var channels = Channels;
        if (channels.Length == 0)
        {
            return false;
        }

        await receipts.ReserveAsync(item, channels, token);
        var sends = channels.Select(channel => DeliverAsync(channel, item.Key, text, payload, token));
        return (await Task.WhenAll(sends)).All(outcome => outcome == ACCEPTED);
    }

    private async Task<string> DeliverAsync(string channel, string key, string text,
        object payload, CancellationToken token)
    {
        var settings = messaging.Value;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(_deadline);
        string outcome;
        try
        {
            var accepted = channel switch
            {
                WEBHOOK => await PostAsync(webhook.Value.Endpoint!, payload, key, limit.Token),
                TELEGRAM => await PostAsync(
                    new Uri($"https://api.telegram.org/bot{settings.TelegramToken}/sendMessage"),
                    new { chat_id = settings.ChatId, text }, null, limit.Token),
                SMTP => await EmailAsync(settings, text, limit.Token),
                _ => throw new InvalidOperationException()
            };
            outcome = accepted ? ACCEPTED : REJECTED;
        }
        catch (SmtpException error) when (error.StatusCode != SmtpStatusCode.GeneralFailure)
        {
            outcome = REJECTED;
        }
        catch (Exception) when (!token.IsCancellationRequested)
        {
            outcome = "unknown";
        }

        await receipts.CompleteAsync(key, channel, outcome, token);
        return outcome;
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

    private const string WEBHOOK = "webhook";
    private const string TELEGRAM = "telegram";
    private const string SMTP = "smtp";
    private const string ACCEPTED = "accepted";
    private const string REJECTED = "rejected";
    private static readonly TimeSpan _deadline = TimeSpan.FromSeconds(10);
}
