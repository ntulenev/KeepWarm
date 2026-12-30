using System.Collections.Immutable;

namespace KeepWarm.Models;

/// <summary>
/// Immutable publication policy replaced on each administrator change.
/// </summary>
public sealed record DashboardPublication
{
    /// <summary>
    /// Validates an explicit snapshot of visitor-visible services.
    /// </summary>
    /// <param name="enabled">
    /// Anonymous access switch.
    /// </param>
    /// <param name="version">
    /// Policy version observed by the editor.
    /// </param>
    /// <param name="jobs">
    /// Selected jobs with independent public labels.
    /// </param>
    public DashboardPublication(bool enabled, PublicationVersion version, ImmutableArray<PublicListing> jobs)
    {
        if (version.Value <= 0 || jobs.IsDefault || jobs.Any(j => j == null) ||
            jobs.DistinctBy(j => j.Job).Count() != jobs.Length)
        {
            throw new InvalidFieldException("jobs", "Select each job once and reload stale settings.");
        }

        var groups = jobs.GroupBy(j => j.Portal.Value, StringComparer.OrdinalIgnoreCase);
        if (groups.Any(g => g.DistinctBy(j => j.Name.Value, StringComparer.OrdinalIgnoreCase).Count() != g.Count()))
        {
            throw new InvalidFieldException("jobs", "Give each service a unique name within its public portal.");
        }

        Enabled = enabled;
        Version = version;
        Jobs = [.. jobs.OrderBy(j => j.Job.Value)];
    }

    /// <summary>
    /// Whether the two public routes are open.
    /// </summary>
    public bool Enabled { get; }

    /// <summary>
    /// Policy revision used for concurrency checks.
    /// </summary>
    public PublicationVersion Version { get; }

    /// <summary>
    /// Private keys and labels approved in one operation.
    /// </summary>
    public ImmutableArray<PublicListing> Jobs { get; }

    /// <summary>
    /// Initial policy for a new installation.
    /// </summary>
    public static DashboardPublication Private { get; } = new(false, new(1), []);
}
