using KeepWarm.Abstractions.Application;
using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;

using Microsoft.Extensions.Options;

namespace KeepWarm.Hosting;

/// <summary>
/// Runs one tick source and a fixed number of consumers.
/// </summary>
internal sealed class Worker : BackgroundService
{
    /// <summary>
    /// Connects the scheduler and scoped execution factory.
    /// </summary>
    /// <param name="scheduler">
    /// Schedule coordinator.
    /// </param>
    /// <param name="registry">
    /// Atomic work queue.
    /// </param>
    /// <param name="scopes">
    /// Scope factory.
    /// </param>
    /// <param name="options">
    /// Worker bounds.
    /// </param>
    /// <param name="clock">
    /// Tick source.
    /// </param>
    /// <param name="logger">
    /// Host diagnostics.
    /// </param>
    public Worker(IScheduler scheduler, IWorkerDispatch registry, IServiceScopeFactory scopes,
        IOptions<Limits> options, TimeProvider clock, ILogger<Worker> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _scheduler = scheduler;
        _registry = registry;
        _scopes = scopes;
        _count = options.Value.Workers;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async override Task StartAsync(CancellationToken cancellationToken)
    {
        await _scheduler.StartAsync(cancellationToken);
        await base.StartAsync(cancellationToken);
    }

    /// <inheritdoc/>
    protected async override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        var tasks = Enumerable.Range(0, _count).Select(_ => ConsumeAsync(lifetime.Token))
            .Append(TickAsync(lifetime.Token)).ToArray();
        _ = await Task.WhenAny(tasks);
        // A fault in the timer must not stay hidden behind idle consumers.
        await lifetime.CancelAsync();
        await Task.WhenAll(tasks);
    }

    /// <inheritdoc/>
    public override Task StopAsync(CancellationToken cancellationToken)
    {
        _registry.StopDispatch();
        return base.StopAsync(cancellationToken);
    }

    private async Task TickAsync(CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1), _clock);
        while (await timer.WaitForNextTickAsync(token))
        {
            try
            {
                await _scheduler.TickAsync(token);
            }
            catch (DispatchException error)
            {
                _logger.LogError("Schedule rejected during dispatch for {JobId}", error.Job.Value);
            }
        }
    }

    private async Task ConsumeAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            var work = await _registry.TakeAsync(token);
            Result result = new(null, RunError.TRANSPORT, 0);
            try
            {
                await using var scope = _scopes.CreateAsyncScope();
                var executor = scope.ServiceProvider.GetRequiredService<IExecutor>();
                result = await executor.SendAsync(work, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                result = new(null, RunError.CANCELLED, 0);
            }
            catch (Exception)
            {
                _logger.LogError("Execution failed for {RunId}", work.Id.Value);
            }
            finally { _registry.Finish(work, result); }
        }
    }

    private readonly IScheduler _scheduler;
    private readonly IWorkerDispatch _registry;
    private readonly IServiceScopeFactory _scopes;
    private readonly TimeProvider _clock;
    private readonly ILogger<Worker> _logger;
    private readonly int _count;
}
