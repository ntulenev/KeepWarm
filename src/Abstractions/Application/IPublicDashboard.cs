using KeepWarm.Models;

namespace KeepWarm.Abstractions.Application;

/// <summary>
/// Reads a restricted view for visitors without operator credentials.
/// </summary>
public interface IPublicDashboard
{
    /// <summary>
    /// Builds the anonymous dashboard only while publication is enabled.
    /// </summary>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    Task<PublishedDashboard?> ReadAsync(CancellationToken token);

    /// <summary>
    /// Renders an unsaved policy without changing anonymous access or its cache.
    /// </summary>
    /// <param name="publication">
    /// Proposed service selection.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    Task<PublishedDashboard> PreviewAsync(DashboardPublication publication, CancellationToken token);
}
