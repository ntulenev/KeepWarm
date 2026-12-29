using KeepWarm.Models;

namespace KeepWarm.Abstractions.Ports;

/// <summary>
/// Performs one outbound request under the host policy.
/// </summary>
public interface IExecutor
{
    /// <summary>
    /// Sends and drains one attempt.
    /// </summary>
    /// <param name="attempt">
    /// Immutable execution snapshot.
    /// </param>
    /// <param name="token">
    /// Host shutdown.
    /// </param>
    /// <returns>
    /// Safe result.
    /// </returns>
    Task<Result> SendAsync(Attempt attempt, CancellationToken token);
}
