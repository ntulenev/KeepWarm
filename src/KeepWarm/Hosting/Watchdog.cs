using KeepWarm.Abstractions.Application;
using KeepWarm.Models;
using KeepWarm.Outbound;

using Microsoft.Extensions.Options;

namespace KeepWarm.Hosting;

/// <summary>
/// Logs operational signals and sends a healthy pulse to an optional independent monitor.
/// </summary>
internal sealed class Watchdog : BackgroundService
{
    /// <summary>
    /// Configures the scheduler monitor.
    /// </summary>
    /// <param name="schedules">
    /// Live schedules.
    /// </param>
    /// <param name="history">
    /// History status and probe.
    /// </param>
    /// <param name="clients">
    /// Policy-restricted HTTP client factory.
    /// </param>
    /// <param name="options">
    /// Private heartbeat settings.
    /// </param>
    /// <param name="clock">
    /// Host clock.
    /// </param>
    /// <param name="logger">
    /// Structured operational log.
    /// </param>
    public Watchdog(ISchedules schedules, IHistory history, IHttpClientFactory clients,
        IOptions<HeartbeatOptions> options, TimeProvider clock, ILogger<Watchdog> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
        _schedules = schedules;
        _history = history;
        _clients = clients;
        _options = options.Value;
        _clock = clock;
    }

    /// <inheritdoc/>
    protected async override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(_options.IntervalSeconds), _clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await InspectAsync(stoppingToken);
        }
    }

    /// <summary>
    /// Logs counters and emits an optional pulse without logging the destination.
    /// </summary>
    /// <param name="token">
    /// Host cancellation.
    /// </param>
    /// <returns>
    /// Completion of one inspection.
    /// </returns>
    internal async Task InspectAsync(CancellationToken token)
    {
        var state = _schedules.Read();
        var health = SchedulerHealth.Inspect(state);
        var status = _history.Status;
        var ready = health.Responsive && status.Operational(state.Now);
        var degraded = !ready || health.Missed > 0 || health.PeakDelayMs >= DELAY_WARNING_MS;
        var level = degraded ? LogLevel.Warning : LogLevel.Information;
        if (_logger.IsEnabled(level))
        {
            _logger.Log(level,
                "Scheduler responsive={Responsive} active={Active} stalled={Stalled} overdue={Overdue} " +
                "missed={Missed} delayMs={DelayMs} pending={Pending} dropped={Dropped} " +
                "writeFailed={WriteFailed} cleanupFailed={CleanupFailed}",
                health.Responsive, health.Active, health.Stalled, health.Overdue, health.Missed,
                health.PeakDelayMs, status.Pending, status.Dropped, status.WriteFailed, status.CleanupFailed);
        }
        if (!ready || _options.Endpoint == null || !await _history.AvailableAsync(token))
        {
            return;
        }

        try
        {
            using var timer = new CancellationTokenSource(_deadline, _clock);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token, timer.Token);
            using var client = _clients.CreateClient(Executor.CLIENT);
            using var response = await client.GetAsync(_options.Endpoint,
                HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (response.IsSuccessStatusCode)
            {
                return;
            }
        }
        catch (Exception) when (!token.IsCancellationRequested)
        {
            // The endpoint may contain a private monitor key.
        }

        _logger.LogWarning("External heartbeat failed");
    }

    private const int DELAY_WARNING_MS = 2000;
    private static readonly TimeSpan _deadline = TimeSpan.FromSeconds(5);
    private readonly ILogger<Watchdog> _logger;
    private readonly ISchedules _schedules;
    private readonly IHistory _history;
    private readonly IHttpClientFactory _clients;
    private readonly HeartbeatOptions _options;
    private readonly TimeProvider _clock;
}
