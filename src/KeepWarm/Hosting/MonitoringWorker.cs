using KeepWarm.Abstractions.Application;
using KeepWarm.Models;
using KeepWarm.Outbound;

namespace KeepWarm.Hosting;

/// <summary>
/// Samples scheduler activity off the dispatch path and sends opt-in notices.
/// </summary>
internal sealed class MonitoringWorker : BackgroundService
{
    /// <summary>
    /// Connects scheduler observations to shared retention and delivery.
    /// </summary>
    /// <param name="monitoring">
    /// Single checkpoint writer.
    /// </param>
    /// <param name="schedules">
    /// Live scheduler heartbeat.
    /// </param>
    /// <param name="history">
    /// Shared retention boundary.
    /// </param>
    /// <param name="settings">
    /// Global notification preferences.
    /// </param>
    /// <param name="delivery">
    /// Configured destinations and delivery receipts.
    /// </param>
    /// <param name="clock">
    /// Service clock.
    /// </param>
    /// <param name="logger">
    /// Host diagnostics.
    /// </param>
    public MonitoringWorker(IMonitoring monitoring, ISchedules schedules, IHistoryReader history,
        IPortalSettings settings, IDelivery delivery, TimeProvider clock,
        ILogger<MonitoringWorker> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _monitoring = monitoring;
        _schedules = schedules;
        _history = history;
        _settings = settings;
        _delivery = delivery;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async override Task StartAsync(CancellationToken cancellationToken)
    {
        // Worker has loaded the catalogue and migrated storage before this point.
        var now = _clock.GetUtcNow();
        _startupGap = await _monitoring.ObserveAsync(now, _history.Status.Policy.Cutoff(now),
            false, _schedules.Read(), cancellationToken);
        await base.StartAsync(cancellationToken);
    }

    /// <inheritdoc/>
    protected async override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(MonitoringLog.Interval, _clock);
        await NotifyAsync(_startupGap, stoppingToken);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                var state = _schedules.Read();
                var gap = await _monitoring.ObserveAsync(state.Heartbeat,
                    _history.Status.Policy.Cutoff(state.Now), false, state, stoppingToken);
                await NotifyAsync(gap, stoppingToken);
            }
            catch (Exception) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogWarning("Scheduler checkpoint unavailable, retrying next interval");
            }
        }
    }

    /// <inheritdoc/>
    public async override Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        if (cancellationToken.IsCancellationRequested)
        {
            return;
        }

        try
        {
            var state = _schedules.Read();
            if (SchedulerHealth.Inspect(state).Responsive)
            {
                _ = await _monitoring.ObserveAsync(state.Now, _history.Status.Policy.Cutoff(state.Now),
                    true, state, cancellationToken);
            }
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Shutdown checkpoint unavailable, retaining the last heartbeat");
        }
    }

    private async Task NotifyAsync(MonitoringGap? gap, CancellationToken token)
    {
        if (gap == null || !_delivery.Configured)
        {
            return;
        }
        try
        {
            if ((await _settings.AlertsAsync(token)).Resumed)
            {
                _ = await _delivery.SendAsync(DeliveryMessage.Resumed(gap), token);
            }
        }
        catch (Exception) when (!token.IsCancellationRequested)
        {
            _logger.LogWarning("Monitoring resumption notice could not be delivered");
        }
    }

    private readonly IMonitoring _monitoring;
    private readonly ISchedules _schedules;
    private readonly IHistoryReader _history;
    private readonly IPortalSettings _settings;
    private readonly IDelivery _delivery;
    private readonly TimeProvider _clock;
    private readonly ILogger<MonitoringWorker> _logger;
    private MonitoringGap? _startupGap;
}
