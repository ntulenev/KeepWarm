using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;
using KeepWarm.Outbound;

using Microsoft.Extensions.Options;

namespace KeepWarm.Hosting;

/// <summary>
/// Sends each reserved notification at most once using the scheduler network policy.
/// </summary>
/// <param name="archive">
/// Transition store.
/// </param>
/// <param name="clients">
/// Restricted outbound transport.
/// </param>
/// <param name="options">
/// Private delivery settings.
/// </param>
internal sealed class Notifier(INotificationOutbox archive, IHttpClientFactory clients,
    IOptions<WebhookOptions> options) : BackgroundService
{
    /// <inheritdoc/>
    protected async override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (options.Value.Endpoint == null)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (await archive.ClaimAsync(stoppingToken) is { } notice)
                {
                    var sent = await SendAsync(notice, stoppingToken);
                    await archive.AcknowledgeAsync(notice.EventId, sent, stoppingToken);
                    continue;
                }
            }
            catch (Exception) when (!stoppingToken.IsCancellationRequested)
            {
                // Storage will be polled again. An ambiguous delivery is never replayed.
            }
            await Task.Delay(_poll, stoppingToken);
        }
    }

    /// <summary>
    /// Posts a minimal JSON envelope without following redirects.
    /// </summary>
    /// <param name="notice">
    /// Reserved transition.
    /// </param>
    /// <param name="token">
    /// Host cancellation.
    /// </param>
    /// <returns>
    /// Whether the receiver acknowledged the event.
    /// </returns>
    internal async Task<bool> SendAsync(Notice notice, CancellationToken token)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(_deadline);
        using var client = clients.CreateClient(Executor.CLIENT);
        var origin = options.Value.ConsoleOrigin?.GetLeftPart(UriPartial.Authority);
        using var message = new HttpRequestMessage(HttpMethod.Post, options.Value.Endpoint)
        {
            Content = JsonContent.Create(new
            {
                eventId = notice.EventId.Value,
                jobId = notice.JobId.Value,
                portal = notice.Portal.Value,
                notice.Kind,
                notice.Time,
                history = origin + "/#history?detail=run&id=" + notice.EventId.Value
            })
        };
        message.Headers.Add("Idempotency-Key", notice.EventId.Value.ToString());
        try
        {
            using var response = await client.SendAsync(message,
                HttpCompletionOption.ResponseHeadersRead, limit.Token);
            return response.IsSuccessStatusCode;
        }
        catch (Exception) when (!token.IsCancellationRequested) { return false; }
    }

    private static readonly TimeSpan _poll = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan _deadline = TimeSpan.FromSeconds(10);
}
