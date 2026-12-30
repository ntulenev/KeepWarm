namespace KeepWarm.Models;

/// <summary>
/// Approved public labels bound to a stable, private schedule identity.
/// </summary>
public sealed record PublicListing
{
    /// <summary>
    /// Rejects address-like labels and missing identifiers.
    /// </summary>
    /// <param name="job">
    /// Internal schedule key.
    /// </param>
    /// <param name="name">
    /// Name shown to visitors.
    /// </param>
    /// <param name="portal">
    /// Public group label.
    /// </param>
    public PublicListing(JobId job, JobName name, PortalName portal)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (job.Value == Guid.Empty || !Safe(name.Value) || !Safe(portal.Value))
        {
            throw new InvalidFieldException("jobs", "Choose a job and use public labels without addresses.");
        }

        Job = job;
        Name = name;
        Portal = portal;
    }

    /// <summary>
    /// Internal identity, excluded from the anonymous response.
    /// </summary>
    public JobId Job { get; }

    /// <summary>
    /// Stable public service label.
    /// </summary>
    public JobName Name { get; }

    /// <summary>
    /// Stable public group label.
    /// </summary>
    public PortalName Portal { get; }

    /// <summary>
    /// Suggests safe starting labels for the administrator to review.
    /// </summary>
    /// <param name="job">
    /// Current schedule definition.
    /// </param>
    public static PublicListing Suggest(Definition job)
    {
        ArgumentNullException.ThrowIfNull(job);
        var spec = job.Spec;
        return new(job.Id, Safe(spec.Name.Value) ? spec.Name : new("Private job"),
            Safe(spec.Portal.Value) ? spec.Portal : new("Private portal"));
    }

    private static bool Safe(string label) => !label.Any(char.IsControl) &&
        !label.Contains("://", StringComparison.Ordinal) &&
        !label.Contains("www.", StringComparison.OrdinalIgnoreCase);
}
