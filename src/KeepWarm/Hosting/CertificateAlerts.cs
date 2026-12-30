using KeepWarm.Abstractions.Application;
using KeepWarm.Abstractions.Ports;
using KeepWarm.Outbound;

namespace KeepWarm.Hosting;

/// <summary>
/// Checks verified certificate dates independently of incident and latency rules.
/// </summary>
internal sealed class CertificateAlerts : BackgroundService
{
    /// <summary>
    /// Connects the current schedule and durable reservations to private channels.
    /// </summary>
    /// <param name="schedules">
    /// Current jobs and maintenance calendar.
    /// </param>
    /// <param name="store">
    /// Certificate evidence and reservations.
    /// </param>
    /// <param name="delivery">
    /// Configured channel senders.
    /// </param>
    /// <param name="clock">
    /// Source of polling time.
    /// </param>
    /// <param name="logger">
    /// Host diagnostics.
    /// </param>
    public CertificateAlerts(ISchedules schedules, ICertificateAlertsStore store, IDelivery delivery,
        TimeProvider clock, ILogger<CertificateAlerts> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _schedules = schedules;
        _store = store;
        _delivery = delivery;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc/>
    protected async override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_delivery.Configured)
        {
            return;
        }

        using var timer = new PeriodicTimer(_poll, _clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await InspectAsync(stoppingToken);
            }
            catch (Exception) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogWarning("Certificate notification check failed. Reserved alerts will not be resent.");
            }
        }
    }

    /// <summary>
    /// Claims only current observations and sends each reserved reminder once.
    /// </summary>
    /// <param name="token">
    /// Shutdown cancellation.
    /// </param>
    internal async Task InspectAsync(CancellationToken token)
    {
        foreach (var alert in await _store.DueAsync(_schedules.Read(), token))
        {
            var state = _schedules.Read();
            if (!state.Suppressed(alert.Portal, state.Now) && await _store.ClaimAsync(alert, token))
            {
                _ = await _delivery.SendAsync(DeliveryMessage.Certificate(alert), token);
            }
        }
    }

    private static readonly TimeSpan _poll = TimeSpan.FromMinutes(5);
    private readonly ISchedules _schedules;
    private readonly ICertificateAlertsStore _store;
    private readonly IDelivery _delivery;
    private readonly TimeProvider _clock;
    private readonly ILogger<CertificateAlerts> _logger;
}
