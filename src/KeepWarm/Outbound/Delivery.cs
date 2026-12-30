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
/// <param name="clock">
/// Source of time and deadlines.
/// </param>
internal sealed class Delivery(IHttpClientFactory clients, IOptions<WebhookOptions> webhook,
    IOptions<MessagingOptions> messaging, IReceipts receipts, TimeProvider clock) : IDelivery
{
    /// <inheritdoc/>
    public bool Configured => Channels.Count != 0;

    /// <inheritdoc/>
    public IReadOnlyList<DeliveryChannel> Channels =>
    [
        .. webhook.Value.Endpoint == null ? Array.Empty<DeliveryChannel>() : [DeliveryChannel.Webhook],
        .. messaging.Value.TelegramToken == null ? Array.Empty<DeliveryChannel>() : [DeliveryChannel.Telegram],
        .. messaging.Value.SmtpHost == null ? Array.Empty<DeliveryChannel>() : [DeliveryChannel.Smtp]
    ];

    /// <inheritdoc/>
    public async Task<DeliveryOutcome> TestAsync(DeliveryChannel channel, CancellationToken token)
    {
        if (!Channels.Contains(channel))
        {
            throw new InvalidFieldException("channel", "Choose a configured channel.");
        }

        var item = new DeliveryEvent(new(Guid.NewGuid().ToString()), DeliveryKind.Test, clock.GetUtcNow());
        await receipts.ReserveAsync(item, [channel], token);
        const string message = "KeepWarm channel test. No incident or job was changed.";
        return await DeliverAsync(channel, item.Key, message,
            new { kind = item.Kind.Value, message, eventId = item.Key.Value, item.Time }, token);
    }

    /// <inheritdoc/>
    public async Task<bool> SendAsync(string text, object payload, DeliveryEvent item, CancellationToken token)
    {
        var channels = Channels;
        if (channels.Count == 0)
        {
            return false;
        }

        await receipts.ReserveAsync(item, channels, token);
        var sends = channels.Select(channel => DeliverAsync(channel, item.Key, text, payload, token));
        return (await Task.WhenAll(sends)).All(outcome => outcome == DeliveryOutcome.Accepted);
    }

    private async Task<DeliveryOutcome> DeliverAsync(DeliveryChannel channel, DeliveryKey key, string text,
        object payload, CancellationToken token)
    {
        var settings = messaging.Value;
        using var timer = new CancellationTokenSource(_deadline, clock);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token, timer.Token);
        DeliveryOutcome outcome;
        try
        {
            var accepted = channel switch
            {
                var c when c == DeliveryChannel.Webhook =>
                    await PostAsync(webhook.Value.Endpoint!, payload, key.Value, limit.Token),
                var c when c == DeliveryChannel.Telegram => await PostAsync(
                    new Uri($"https://api.telegram.org/bot{settings.TelegramToken}/sendMessage"),
                    new { chat_id = settings.ChatId, text }, null, limit.Token),
                var c when c == DeliveryChannel.Smtp => await EmailAsync(settings, text, limit.Token),
                _ => throw new InvalidOperationException()
            };
            outcome = accepted ? DeliveryOutcome.Accepted : DeliveryOutcome.Rejected;
        }
        catch (SmtpException error) when (error.StatusCode != SmtpStatusCode.GeneralFailure)
        {
            outcome = DeliveryOutcome.Rejected;
        }
        catch (Exception) when (!token.IsCancellationRequested)
        {
            outcome = DeliveryOutcome.Unknown;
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

    private static readonly TimeSpan _deadline = TimeSpan.FromSeconds(10);
}
