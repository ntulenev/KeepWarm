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
    /// Scheduled slot, absent only on manual calls.
    /// </summary>
    public DateTimeOffset? Due
    {
        get;
        init => field = RequireDue(value, Skip);
    } = RequireDue(Due, Skip);

    /// <summary>
    /// Actual dispatch instant, unavailable for skips and some older completed events.
    /// </summary>
    public DateTimeOffset? Start { get; } = ValidateStart(Start, Finish, Skip);

    private static DateTimeOffset? ValidateStart(DateTimeOffset? start, DateTimeOffset? finish, SkipReason? skip)
    {
        if (skip != null ? start != null : start == null && finish == null)
        {
            throw new InvalidFieldException("start", "A running attempt needs a start and a skip cannot have one.");
        }

        return start;
    }

    /// <summary>
    /// Completion instant, present exactly when a result exists.
    /// </summary>
    public DateTimeOffset? Finish { get; } = Finish.HasValue == (Result != null) ? Finish :
        throw new InvalidFieldException("finish", "A result requires a completion time.");

    /// <summary>
    /// Only completed attempts have a response or execution error.
    /// </summary>
    public Result? Result { get; } = Skip == null || Result == null ? Result :
        throw new InvalidFieldException("result", "A skipped slot cannot have a result.");

    /// <summary>
    /// Reason for a skipped slot.
    /// </summary>
    public SkipReason? Skip { get; } = Skip;

    /// <summary>
    /// Whether this success ended a failure streak.
    /// </summary>
    public bool Recovery
    {
        get;
        init => field = RequireRecovery(value, Result);
    } = RequireRecovery(Recovery, Result);

    private static bool RequireRecovery(bool value, Result? result) =>
        !value || result is { Error: null } ? value :
            throw new InvalidFieldException("recovery", "Only a success may record recovery.");

    private static DateTimeOffset? RequireDue(DateTimeOffset? due, SkipReason? skip) =>
        skip == null || due != null ? due :
            throw new InvalidFieldException("due", "A skipped slot requires a due time.");

    /// <summary>
    /// Completes an active attempt with one terminal result.
    /// </summary>
    /// <param name="finish">
    /// Server completion time.
    /// </param>
    /// <param name="result">
    /// Final attempt outcome.
    /// </param>
    /// <param name="recovery">
    /// Whether this success ends a streak.
    /// </param>
    public Run Complete(DateTimeOffset finish, Result result, bool recovery = false)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (Start == null || Finish != null)
        {
            throw new InvalidOperationException("Only a running attempt can finish.");
        }

        return new(Id, JobId, Revision, Name, Description, Method, Url, Timeout, Due,
            Start, finish, result, null, recovery, Portal);
    }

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
            spec.Payload.Method, spec.Target.Display, spec.Timeout, due, start, null,
            null, skip == null ? null : new(skip), false, spec.Portal);
    }
}
