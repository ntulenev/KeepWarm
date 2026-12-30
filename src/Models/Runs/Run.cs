namespace KeepWarm.Models;

/// <summary>
/// Redacted attempt or scheduling event.
/// </summary>
/// <param name="Id">
/// Unique run identifier.
/// </param>
/// <param name="JobId">
/// Originating job.
/// </param>
/// <param name="Revision">
/// Configuration at dispatch.
/// </param>
/// <param name="Name">
/// Original job name.
/// </param>
/// <param name="Description">
/// Original purpose.
/// </param>
/// <param name="Method">
/// HTTP verb.
/// </param>
/// <param name="Url">
/// Safe URL without query.
/// </param>
/// <param name="Timeout">
/// Deadline in seconds.
/// </param>
/// <param name="Due">
/// Scheduled time.
/// </param>
/// <param name="Start">
/// Actual start.
/// </param>
/// <param name="Finish">
/// Completion time.
/// </param>
/// <param name="Result">
/// Final response if completed.
/// </param>
/// <param name="Skip">
/// Reason the scheduled slot was missed.
/// </param>
/// <param name="Recovery">
/// Success immediately following failure.
/// </param>
/// <param name="Portal">
/// Portal at dispatch.
/// </param>
public sealed record Run(
    RunId Id,
    JobId JobId,
    Revision Revision,
    JobName Name,
    Purpose Description,
    RequestVerb Method,
    RedactedUrl Url,
    RequestTimeout Timeout,
    DateTimeOffset? Due,
    DateTimeOffset? Start,
    DateTimeOffset? Finish,
    Result? Result,
    SkipReason? Skip,
    bool Recovery,
    PortalName Portal = default)
{
    /// <summary>
    /// Only a committed job revision can appear in history.
    /// </summary>
    public Revision Revision { get; } = Revision.Value > 0 ? Revision :
        throw new InvalidFieldException("revision", "Use a committed revision.");

    /// <summary>
    /// The event must have an identity before being retained.
    /// </summary>
    public RunId Id
    {
        get;
        init => field = RequireId(value);
    } = RequireId(Id);

    /// <summary>
    /// The job identity remains available after removal.
    /// </summary>
    public JobId JobId { get; } = JobId.Value != Guid.Empty ? JobId :
        throw new InvalidFieldException("jobId", "Choose a valid job.");

    private static RunId RequireId(RunId id) => id.Value != Guid.Empty ? id :
        throw new InvalidFieldException("runId", "Choose a valid event.");

    /// <summary>
    /// Job name at dispatch.
    /// </summary>
    public JobName Name
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(value));
    } = Name ?? throw new ArgumentNullException(nameof(Name));

    /// <summary>
    /// Job purpose at dispatch.
    /// </summary>
    public Purpose Description { get; } = Description ?? throw new ArgumentNullException(nameof(Description));

    /// <summary>
    /// Request location without query data.
    /// </summary>
    public RedactedUrl Url { get; } = Url ?? throw new ArgumentNullException(nameof(Url));

    /// <summary>
    /// HTTP method at dispatch.
    /// </summary>
    public RequestVerb Method { get; } = Method ?? throw new ArgumentNullException(nameof(Method));

    /// <summary>
    /// Timeout at dispatch.
    /// </summary>
    public RequestTimeout Timeout { get; } = Timeout ?? throw new ArgumentNullException(nameof(Timeout));

    /// <summary>
    /// Maintenance at completion, or unknown for legacy and skipped records.
    /// </summary>
    public bool? InMaintenance { get; init; }

    /// <summary>
    /// Instant used for history windows.
    /// </summary>
    public DateTimeOffset Time => Finish ?? Due ?? Start!.Value;

    /// <summary>
    /// Current state of this record.
    /// </summary>
    public RunOutcome Outcome => new(Skip != null ? RunOutcome.SKIPPED
        : Result == null ? RunOutcome.RUNNING
        : Result.Error?.Value == RunError.CANCELLED ? RunOutcome.CANCELLED
        : Result.Error == null ? RunOutcome.SUCCESS : RunOutcome.FAILURE);

    /// <summary>
    /// Creates a data-minimised record for display or history.
    /// </summary>
    /// <param name="job">
    /// Versioned definition.
    /// </param>
    /// <param name="id">
    /// Event identity.
    /// </param>
    /// <param name="due">
    /// Scheduled slot.
    /// </param>
    /// <param name="start">
    /// Actual start time.
    /// </param>
    /// <param name="skip">
    /// Optional scheduling reason.
    /// </param>
    /// <returns>
    /// Independent immutable record.
    /// </returns>
    public static Run Create(Definition job, RunId id, DateTimeOffset? due,
        DateTimeOffset? start, string? skip = null)
    {
        ArgumentNullException.ThrowIfNull(job);
        var spec = job.Spec;
        return new(id, job.Id, job.Revision, spec.Name, spec.Description,
            spec.Payload.Method, new(spec.Target.Safe), spec.Timeout, due, start, null,
            null, skip == null ? null : new(skip), false, spec.Portal);
    }
}
