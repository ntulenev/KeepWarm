using KeepWarm.Abstractions.Application;
using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;
using KeepWarm.Outbound;

namespace KeepWarm.Hosting;

/// <summary>
/// Groups sustained scheduler misses by portal without affecting HTTP incidents.
/// </summary>
/// <param name="service">
/// Current schedules.
/// </param>
/// <param name="history">
/// Durable scheduled evidence.
/// </param>
/// <param name="queue">
/// Episode reservations.
/// </param>
/// <param name="delivery">
/// Configured delivery channels.
/// </param>
/// <param name="clock">
/// Host timer source.
/// </param>
internal sealed class MissedAlerts(ISchedules service, IHistory history, IMissedAlertsStore queue,
    IDelivery delivery, TimeProvider clock) : BackgroundService
{
    /// <inheritdoc/>
    protected async override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!delivery.Configured)
        {
            return;
        }

        using var timer = new PeriodicTimer(_poll, clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await InspectAsync(stoppingToken);
            }
            catch (Exception) when (!stoppingToken.IsCancellationRequested)
            {
                // A failed poll can resume. An already claimed batch is never replayed.
            }
        }
    }

    /// <summary>
    /// Sends a single message for each portal with new sustained misses.
    /// </summary>
    /// <param name="token">
    /// Host cancellation.
    /// </param>
    internal async Task InspectAsync(CancellationToken token)
    {
        if (!await queue.EnabledAsync(token))
        {
            return;
        }

        var state = service.Read();
        var ids = state.Jobs.Where(j => j.Job.Spec.Enabled).Select(j => j.Job.Id).ToArray();
        if (ids.Length == 0)
        {
            return;
        }

        var filter = new HistoryFilter(Period.Select("1h", state.Now), null, null, null, null, null, null, null);
        var activity = await history.ActivityAsync(filter, ids, token);
        var writer = history.Status;
        if (writer.WriterHealthy && writer.Pending == 0)
        {
            await NotifyAsync(state, activity, token);
        }
    }

    /// <summary>
    /// Uses the dashboard classification and claims each episode once.
    /// </summary>
    /// <param name="state">
    /// Schedules at inspection.
    /// </param>
    /// <param name="activity">
    /// Latest committed slots.
    /// </param>
    /// <param name="token">
    /// Host cancellation.
    /// </param>
    internal async Task NotifyAsync(Snapshot state, JobActivity activity, CancellationToken token)
    {
        var warnings = state.Jobs.Select(job => new
        {
            job.Job.Spec.Portal,
            Status = WarmingStatus.Inspect(job, state, activity.Schedules.GetValueOrDefault(job.Job.Id), true)
        }).Where(x => x.Status.State.Value == "overdue").GroupBy(x => x.Portal);

        foreach (var portal in warnings)
        {
            var item = new DeliveryEvent(new(Guid.NewGuid().ToString()), DeliveryKind.Missed, state.Now);
            var events = portal.Select(x => x.Status.Evidence!.Id).ToArray();
            var jobIds = await queue.ClaimAsync(item, portal.Key, events, token);
            if (jobIds.Length == 0)
            {
                continue;
            }

            var text = $"KeepWarm missed checks · {portal.Key.Value} · {jobIds.Length} affected · {state.Now:u}";
            _ = await delivery.SendAsync(text, new
            {
                eventId = item.Key.Value,
                kind = item.Kind.Value,
                item.Time,
                portal = portal.Key.Value,
                jobIds = jobIds.Select(id => id.Value)
            }, item, token);
        }
    }

    private static readonly TimeSpan _poll = TimeSpan.FromSeconds(30);
}
