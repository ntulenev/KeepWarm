using KeepWarm.Models;

namespace KeepWarm.Abstractions.Application;

/// <summary>
/// Manages scheduling for the hosted service.
/// </summary>
public interface IScheduler
{
    /// <summary>
    /// Loads durable definitions before serving requests.
    /// </summary>
    /// <param name="token">
    /// Host cancellation.
    /// </param>
    /// <returns>
    /// Initialization completion.
    /// </returns>
    Task StartAsync(CancellationToken token);

    /// <summary>
    /// Dispatches the next aligned slots.
    /// </summary>
    /// <param name="token">
    /// Host cancellation.
    /// </param>
    /// <returns>
    /// Tick completion.
    /// </returns>
    Task TickAsync(CancellationToken token);
}
