using KeepWarm.Models;

namespace KeepWarm.Transport;

/// <summary>
/// Administrator request to preview or update anonymous dashboard access.
/// </summary>
/// <param name="Published">
/// Explicit publication switch.
/// </param>
/// <param name="Version">
/// Last observed version, required for selection changes.
/// </param>
/// <param name="Jobs">
/// Complete selection. Omission retains the previously approved jobs.
/// </param>
public sealed record PublicationChange(bool? Published, long? Version = null, ListingInput?[]? Jobs = null)
{
    /// <summary>
    /// Converts a wire draft to an immutable selection of current jobs.
    /// </summary>
    /// <param name="current">
    /// Saved policy for a switch-only change.
    /// </param>
    /// <param name="snapshot">
    /// Live schedules.
    /// </param>
    public DashboardPublication Parse(DashboardPublication current, Snapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(snapshot);
        if (Published is not { } enabled || (Jobs != null && Version == null))
        {
            throw new InvalidFieldException("published", "Choose access and supply the current selection version.");
        }

        var live = snapshot.Jobs.Select(j => j.Job.Id).ToHashSet();
        if (Jobs?.Length > live.Count)
        {
            throw new InvalidFieldException("jobs", "Reload the list and choose existing jobs.");
        }

        return new(enabled, Version is { } value ? new(value) : current.Version,
            Jobs == null ? [.. current.Jobs.Where(j => live.Contains(j.Job))] :
            [.. Jobs.Select(j => j?.Parse() ?? throw new InvalidFieldException("jobs", "Select a valid job."))]);
    }

    /// <summary>
    /// Lists internal labels beside the separately approved public names.
    /// </summary>
    /// <param name="current">
    /// Saved policy.
    /// </param>
    /// <param name="snapshot">
    /// Live schedules.
    /// </param>
    public static object Options(DashboardPublication current, Snapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(snapshot);
        var selected = current.Jobs.ToDictionary(j => j.Job);
        return new
        {
            published = current.VisibleIn(snapshot),
            version = current.Version.Value,
            jobs = snapshot.Jobs.Select(j => j.Job).OrderBy(j => j.Spec.Portal.Value, StringComparer.Ordinal)
                .ThenBy(j => j.Spec.Name.Value, StringComparer.Ordinal).Select(j =>
                {
                    var approved = selected.TryGetValue(j.Id, out var label);
                    label ??= PublicListing.Suggest(j);
                    return new
                    {
                        id = j.Id.Value,
                        name = j.Spec.Name.Value,
                        portal = j.Spec.Portal.Value,
                        selected = approved,
                        publicName = label.Name.Value,
                        publicPortal = label.Portal.Value
                    };
                })
        };
    }

    /// <summary>
    /// Projects identical public fields for visitors and the administrator preview.
    /// </summary>
    /// <param name="report">
    /// Scoped scheduled health.
    /// </param>
    public static object Visitor(PublishedDashboard report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return new
        {
            report.AsOf,
            incompleteHours = report.IncompleteHours,
            jobs = report.Jobs.Select(job => new
            {
                name = job.Name.Value,
                portal = job.Portal.Value,
                status = job.Status.Value,
                uptime = job.Uptime.Percentage,
                maintenance = job.Maintenance is { } w ? new { w.Starts, w.Ends } : null,
                chart = job.Chart.Select(sample => sample.Percentage)
            })
        };
    }
}
