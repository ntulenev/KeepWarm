using KeepWarm.Abstractions.Application;
using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;

using Microsoft.Extensions.Options;

namespace KeepWarm.Logic;

/// <summary>
/// Restores process state on startup and dispatches due requests for the worker.
/// </summary>
/// <param name="registry">
/// Shared claim queue and catalogue.
/// </param>
/// <param name="storage">
/// Committed definitions.
/// </param>
/// <param name="options">
/// Configured catalogue limit.
/// </param>
/// <param name="history">
/// Retained job health.
/// </param>
/// <param name="portals">
/// Portal maintenance windows.
/// </param>
public sealed class Scheduler(IScheduleRegistry registry, IStorage storage,
    IOptions<Limits> options, IMetricPipeline history,
    IPortalSettings portals) : IScheduler
{
    /// <inheritdoc/>
    public async Task StartAsync(CancellationToken token)
    {
        var jobs = await storage.LoadAsync(token);
        if (jobs.Count > options.Value.Jobs)
        {
            throw new InvalidOperationException("Catalogue exceeds configured limit.");
        }

        foreach (var job in jobs)
        {
            registry.Publish(job.Id, job);
        }
        await portals.InitializeAsync(token);
        await history.InitializeAsync(token);
    }

    /// <inheritdoc/>
    public Task TickAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        _ = registry.Dispatch();
        return Task.CompletedTask;
    }
}
