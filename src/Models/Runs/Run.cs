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
    string Name,
    string Description,
    string Method,
    string Url,
    int Timeout,
    DateTimeOffset? Due,
    DateTimeOffset? Start,
    DateTimeOffset? Finish,
    Result? Result,
    string? Skip,
    bool Recovery,
    PortalName Portal = default)
{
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
    public string Outcome => Skip != null ? RunOutcome.SKIPPED
        : Result == null ? RunOutcome.RUNNING
        : Result.Error == RunError.CANCELLED ? RunOutcome.CANCELLED
        : Result.Error == null ? RunOutcome.SUCCESS : RunOutcome.FAILURE;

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
        return new(id, job.Id, job.Revision, spec.Name.Value, spec.Description.Value,
            spec.Payload.Method, spec.Target.Safe, spec.Timeout.Seconds, due, start, null,
            null, skip, false, spec.Portal);
    }
}
