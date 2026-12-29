using KeepWarm.Abstractions.Application;
using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;
using KeepWarm.Outbound;

namespace KeepWarm.Hosting;

/// <summary>
/// Sends the most recent completed UTC day or week at most once per cadence.
/// </summary>
/// <param name="archive">
/// Durable period reservations.
/// </param>
/// <param name="history">
/// Retained measurements.
/// </param>
/// <param name="channels">
/// Configured delivery channels.
/// </param>
/// <param name="clock">
/// Host clock.
/// </param>
internal sealed class Digests(INotificationOutbox archive, IHistory history,
    IDelivery channels, TimeProvider clock) : BackgroundService
{
    /// <inheritdoc/>
    protected async override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!channels.Configured)
        {
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await SendAsync(false, stoppingToken);
                await SendAsync(true, stoppingToken);
            }
            catch (Exception) when (!stoppingToken.IsCancellationRequested)
            {
                // Storage may be offline. Never replay a reserved delivery.
            }
        }
    }

    /// <summary>
    /// Reserves and reports the last closed UTC period.
    /// </summary>
    /// <param name="weekly">
    /// Select a Monday-to-Monday window.
    /// </param>
    /// <param name="token">
    /// Host cancellation.
    /// </param>
    /// <returns>
    /// Completion of delivery accounting.
    /// </returns>
    internal async Task SendAsync(bool weekly, CancellationToken token)
    {
        var now = clock.GetUtcNow();
        var end = new DateTimeOffset(now.UtcDateTime.Date);
        if (weekly)
        {
            var days = ((int)end.DayOfWeek + Retention.WEEK - (int)DayOfWeek.Monday) % Retention.WEEK;
            end = end.AddDays(-days);
        }

        if (!await archive.ReserveAsync(weekly, end, token))
        {
            return;
        }

        var period = Period.Select(weekly ? "7d" : "24h", end);
        var report = await history.TotalsAsync(new(period, null, null, null, null, null, null, null), token);
        var counts = report.Statistics;
        var state = history.Status;
        var partial = state.Policy.Cutoff(now) > period.From || state.Policy.Coverage > period.From
            || state.Dropped > 0 || state.WriteFailed || state.Pending > 0;
        var kind = weekly ? "weekly" : "daily";
        var text = $"KeepWarm {kind} to {end:u} · {counts.Success} passed · {counts.Failed} failed · " +
            $"{counts.Skipped} skipped · {counts.Cancelled} cancelled" + (partial ? " · partial coverage" : "");
        var sent = await channels.SendAsync(text, new
        {
            kind,
            period.From,
            period.To,
            partial,
            counts.Success,
            counts.Failed,
            counts.Skipped,
            counts.Cancelled,
            counts.Rate,
            counts.Average,
            counts.P95
        }, new($"{kind}-{end:yyyyMMdd}", kind, end), token);
        await archive.RecordAsync(weekly, end, sent, token);
    }
}
