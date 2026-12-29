using KeepWarm.Abstractions.Application;

namespace KeepWarm.Hosting;

/// <summary>
/// Deletes expired data on startup and hourly, retrying failures sooner.
/// </summary>
/// <param name="history">
/// Retention coordinator.
/// </param>
/// <param name="clock">
/// Server clock.
/// </param>
internal sealed class HistoryCleanup(IMetricPipeline history, TimeProvider clock) : BackgroundService
{
    /// <inheritdoc/>
    protected async override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await history.CleanAsync(stoppingToken);
            var delay = history.Status.CleanupFailed ? TimeSpan.FromMinutes(1) : TimeSpan.FromHours(1);
            await Task.Delay(delay, clock, stoppingToken);
        }
    }
}
