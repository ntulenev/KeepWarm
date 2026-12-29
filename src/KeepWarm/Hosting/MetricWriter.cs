using KeepWarm.Abstractions.Application;

namespace KeepWarm.Hosting;

/// <summary>
/// Delivers pending results, stopping after the scheduler releases its claims.
/// </summary>
/// <param name="history">
/// Metrics coordinator.
/// </param>
internal sealed class MetricWriter(IMetricPipeline history) : BackgroundService
{
    /// <inheritdoc/>
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        history.DrainAsync(stoppingToken);
}
