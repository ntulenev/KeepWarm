namespace KeepWarm.Models;

/// <summary>
/// Versioned durable state of a job.
/// </summary>
/// <param name="Id">
/// Stable job identifier.
/// </param>
/// <param name="Revision">
/// Committed version.
/// </param>
/// <param name="Spec">
/// Validated configuration.
/// </param>
public sealed record Definition(
    JobId Id,
    Revision Revision,
    JobSpec Spec)
{
    /// <summary>
    /// Builds a successor with consistent health and scheduling boundaries.
    /// </summary>
    /// <param name="current">
    /// Current schedule, absent on creation.
    /// </param>
    /// <param name="spec">
    /// Proposed job settings.
    /// </param>
    /// <param name="now">
    /// Time of the decision.
    /// </param>
    /// <param name="jobs">
    /// Catalogue used for staggering.
    /// </param>
    /// <param name="stagger">
    /// Maximum spacing in seconds.
    /// </param>
    public static Definition Schedule(JobView? current, JobSpec spec,
        DateTimeOffset now, IEnumerable<JobView> jobs, int stagger)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(jobs);
        var prior = current?.Job;
        var next = new Definition(prior?.Id ?? new(Guid.NewGuid()),
            Revision.Next(prior?.Revision), spec);
        if (prior != null && next.ContinuesHealth(prior))
        {
            next = next with { HealthSince = prior.HealthSince };
        }
        if (!spec.Enabled)
        {
            return next;
        }
        if (prior != null && prior.Spec.Enabled && prior.Spec.Interval == spec.Interval &&
            next.HealthSince == prior.HealthSince)
        {
            return next with
            {
                CadenceSince = prior.CadenceSince,
                FirstExpected = prior.FirstExpected
            };
        }
        var anchor = CapacityPreview.Anchor(next, now, jobs, stagger);
        return next with
        {
            CadenceSince = next.Revision,
            FirstExpected = current == null ? new Job(next, anchor).State.Next :
                Job.NextDue(current, next, anchor)
        };
    }

    /// <summary>
    /// First due time to publish only when starting a new cadence.
    /// </summary>
    public DateTimeOffset? InitialDue => CadenceSince == Revision ? FirstExpected : null;

    /// <summary>
    /// Restores the saved cadence without dispatching elapsed slots.
    /// </summary>
    /// <param name="now">
    /// Time at which the catalogue is loaded.
    /// </param>
    public DateTimeOffset? ResumeAt(DateTimeOffset now) =>
        Spec.Enabled && (SavedDue ?? FirstExpected) is { } anchor
            ? Spec.Interval.AtOrAfter(anchor, now)
            : null;

    /// <summary>
    /// Next deadline after the latest durable scheduled result, if any.
    /// </summary>
    public DateTimeOffset? SavedDue { get; init; }

    private static InvalidFieldException InvalidBoundary() =>
        new("revision", "Health and cadence cannot start after the job revision.");

    private static Revision RequireVersion(Revision version) =>
        version.Value > 0 ? version :
            throw new InvalidFieldException("revision", "Use a committed revision.");

    /// <summary>
    /// Nonempty schedule identity.
    /// </summary>
    public JobId Id { get; } = Id.Value != Guid.Empty ? Id :
        throw new InvalidFieldException("jobId", "Choose a valid job.");

    /// <summary>
    /// Current committed revision.
    /// </summary>
    public Revision Revision
    {
        get;
        init => field = value.Value >= Math.Max(HealthSince.Value, CadenceSince.Value) ?
            RequireVersion(value) : throw InvalidBoundary();
    } = RequireVersion(Revision);

    /// <summary>
    /// Validated request settings.
    /// </summary>
    public JobSpec Spec
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(value));
    } = Spec ?? throw new ArgumentNullException(nameof(Spec));

    /// <summary>
    /// Earliest revision with comparable health results.
    /// </summary>
    public Revision HealthSince
    {
        get;
        init => field = value.Value <= Revision.Value ?
            RequireVersion(value) : throw InvalidBoundary();
    } = Revision;

    /// <summary>
    /// First revision of the current scheduling period.
    /// </summary>
    public Revision CadenceSince
    {
        get;
        init => field = value.Value <= Revision.Value ?
            RequireVersion(value) : throw InvalidBoundary();
    } = new(1);

    /// <summary>
    /// First due slot after enabling or rescheduling, if known.
    /// </summary>
    public DateTimeOffset? FirstExpected { get; init; }

    /// <summary>
    /// Keeps the health baseline only when the observed request is unchanged.
    /// </summary>
    /// <param name="previous">
    /// Last committed definition.
    /// </param>
    public bool ContinuesHealth(Definition previous)
    {
        ArgumentNullException.ThrowIfNull(previous);
        var old = previous.Spec;
        return Id == previous.Id && Spec.Portal == old.Portal && Spec.Payload == old.Payload &&
            Spec.Checks == old.Checks && Spec.Timeout == old.Timeout &&
            Spec.Target.Address.OriginalString == old.Target.Address.OriginalString;
    }
}
