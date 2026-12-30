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
/// <param name="channels">
/// Configured delivery channels.
/// </param>
/// <param name="options">
/// Private delivery settings.
/// </param>
/// <param name="clock">
/// Source of time and deadlines.
/// </param>
internal sealed class Notifier(INotificationOutbox archive, IDelivery channels,
    IOptions<WebhookOptions> options, TimeProvider clock) : BackgroundService
{
    /// <inheritdoc/>
    protected async override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!channels.Configured)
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
            await Task.Delay(_poll, clock, stoppingToken);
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
    internal Task<bool> SendAsync(Notice notice, CancellationToken token)
    {
        var origin = options.Value.ConsoleOrigin?.GetLeftPart(UriPartial.Authority);
        var history = origin + "/#history?detail=run&id=" + notice.EventId.Value;
        var text = $"KeepWarm {notice.Kind.Value} · {notice.Portal.Value} · job {notice.JobId.Value} · {notice.Time:u}";
        return channels.SendAsync(origin == null ? text : text + " " + history, new
        {
            eventId = notice.EventId.Value,
            jobId = notice.JobId.Value,
            portal = notice.Portal.Value,
            kind = notice.Kind.Value,
            notice.Time,
            history
        }, new(new(notice.EventId.Value.ToString()), notice.Kind, notice.Time), token);
    }

    private static readonly TimeSpan _poll = TimeSpan.FromSeconds(2);
}
