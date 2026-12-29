using KeepWarm.Models;

namespace KeepWarm.Abstractions.Application;

/// <summary>
/// Operates and inspects a single-host catalogue.
/// </summary>
public interface ISchedules : IScheduler
{
    /// <summary>
    /// Reads the current catalogue and retained events.
    /// </summary>
    /// <returns>
    /// Immutable snapshot.
    /// </returns>
    Snapshot Read();

    /// <summary>
    /// Validates and executes a configuration or dispatch command.
    /// </summary>
    /// <param name="change">
    /// Requested operation.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    /// <returns>
    /// New state or accepted claim.
    /// </returns>
    Task<Receipt> ExecuteAsync(Change change, CancellationToken token);
}
