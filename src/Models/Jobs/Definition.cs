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
        init => field = RequireVersion(value);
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
        init => field = RequireVersion(value);
    } = Revision;

    /// <summary>
    /// First revision of the current scheduling period.
    /// </summary>
    public Revision CadenceSince
    {
        get;
        init => field = RequireVersion(value);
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
