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
    /// Earliest revision with comparable health results.
    /// </summary>
    public Revision HealthSince { get; init; } = Revision;

    /// <summary>
    /// First revision of the current scheduling period.
    /// </summary>
    public Revision CadenceSince { get; init; } = new(1);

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
