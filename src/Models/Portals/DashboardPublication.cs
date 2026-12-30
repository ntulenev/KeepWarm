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

        if (enabled && jobs.Length == 0)
        {
            throw new InvalidFieldException("jobs", "Choose at least one job or turn off publishing.");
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
    /// Retains the current labels for jobs still present on the server.
    /// </summary>
    /// <param name="snapshot">
    /// Current schedules.
    /// </param>
    public ImmutableArray<PublicListing> Remaining(Snapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var live = snapshot.Jobs.Select(j => j.Job.Id).ToHashSet();
        return [.. Jobs.Where(j => live.Contains(j.Job))];
    }

    /// <summary>
    /// Verifies a proposed publication against the live selection and version.
    /// </summary>
    /// <param name="draft">
    /// Requested publication.
    /// </param>
    /// <param name="snapshot">
    /// Current schedules.
    /// </param>
    public void ValidateReplacement(DashboardPublication draft, Snapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (Version != draft.Version)
        {
            throw new RejectedException(RejectionCode.Stale);
        }
        if (draft.Remaining(snapshot).Length != draft.Jobs.Length)
        {
            throw new RejectedException(RejectionCode.Missing);
        }
    }

    /// <summary>
    /// Advances the publication version only for an effective change.
    /// </summary>
    /// <param name="draft">
    /// Requested publication.
    /// </param>
    /// <param name="snapshot">
    /// Current schedules.
    /// </param>
    public DashboardPublication Replace(DashboardPublication draft, Snapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ValidateReplacement(draft, snapshot);
        return Enabled == draft.Enabled && Jobs.SequenceEqual(draft.Jobs) ? this :
            new(draft.Enabled, new(checked(Version.Value + 1)), draft.Jobs);
    }

    /// <summary>
    /// Checks that at least one approved service still exists.
    /// </summary>
    /// <param name="snapshot">
    /// Current schedules.
    /// </param>
    public bool VisibleIn(Snapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (!Enabled)
        {
            return false;
        }

        var live = snapshot.Jobs.Select(j => j.Job.Id).ToHashSet();
        return Jobs.Any(j => live.Contains(j.Job));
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
