using KeepWarm.Abstractions.Application;

namespace KeepWarm.Hosting;

/// <summary>
/// Runs the writer before producers start and drains it after producers stop.
/// </summary>
internal sealed class MetricWriter : BackgroundService
{
    /// <summary>
    /// Connects the writer and shutdown diagnostics.
    /// </summary>
    /// <param name="history">
    /// Metric pipeline.
    /// </param>
    /// <param name="logger">
    /// Structured operational log.
    /// </param>
    public MetricWriter(IMetricPipeline history, ILogger<MetricWriter> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
        _history = history;
    }

    /// <inheritdoc/>
    protected async override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await _history.DrainAsync(stoppingToken);
        var status = _history.Status;
        var level = status.Pending == 0 && status.WriterHealthy ? LogLevel.Information : LogLevel.Error;
        if (_logger.IsEnabled(level))
        {
            _logger.Log(level,
                "Metrics stopped pending={Pending} dropped={Dropped}", status.Pending, status.Dropped);
        }
    }

    private readonly IMetricPipeline _history;
    private readonly ILogger<MetricWriter> _logger;
}
