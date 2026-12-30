namespace KeepWarm.Models;

/// <summary>
/// Validated history selection.
/// </summary>
/// <param name="Period">
/// UTC bounds.
/// </param>
/// <param name="Job">
/// Optional job filter.
/// </param>
/// <param name="Run">
/// Optional single record.
/// </param>
/// <param name="Outcome">
/// Outcome to include.
/// </param>
/// <param name="Trigger">
/// Manual or scheduled.
/// </param>
/// <param name="Code">
/// Exact status.
/// </param>
/// <param name="Before">
/// Exclusive cursor timestamp.
/// </param>
/// <param name="Tie">
/// Identifier at the cursor.
/// </param>
/// <param name="Portal">
/// Optional grouping.
/// </param>
public sealed record HistoryFilter(
    Period Period,
    JobId? Job,
    RunId? Run,
    RunOutcome? Outcome,
    RunTrigger? Trigger,
    ResponseStatus? Code,
    DateTimeOffset? Before,
    RunId? Tie,
    PortalName? Portal = null)
{
    /// <summary>
    /// Selects live jobs in scope independently of event-level filters.
    /// </summary>
    /// <param name="snapshot">
    /// Current configuration.
    /// </param>
    /// <returns>
    /// Jobs matching the requested portal and identifier.
    /// </returns>
    public IEnumerable<JobView> VisibleJobs(Snapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return snapshot.Jobs.Where(j => (Job == null || j.Job.Id == Job) &&
            (Portal == null || j.Job.Spec.Portal == Portal));
    }

    /// <summary>
    /// Optional job identity for scoped history.
    /// </summary>
    public JobId? Job
    {
        get;
        init => field = ValidateJob(value);
    } = ValidateJob(Job);

    private static JobId? ValidateJob(JobId? job) => job?.Value == Guid.Empty ?
        throw new InvalidFieldException("jobId", "Choose a valid job.") : job;

    private static RunId? ValidateRun(RunId? run) => run?.Value == Guid.Empty ?
        throw new InvalidFieldException("runId", "Choose a valid run.") : run;

    private static Period Validate(Period period, RunId? run)
    {
        ArgumentNullException.ThrowIfNull(period);
        if (period.IsLookup && run == null)
        {
            throw new InvalidFieldException("runId", "Choose a run for a direct lookup.");
        }

        return period;
    }

    /// <summary>
    /// Validated range for this selection.
    /// </summary>
    public Period Period
    {
        get;
        init => field = Validate(value, Run);
    } = Validate(Period, Run);

    /// <summary>
    /// An event lookup remains bound to its original identifier.
    /// </summary>
    public RunId? Run { get; } = ValidateRun(Run);

    /// <summary>
    /// Identifier paired with the stable pagination time.
    /// </summary>
    public RunId? Tie { get; } = ValidateRun(Tie);

    /// <summary>
    /// Validated result class.
    /// </summary>
    public RunOutcome? Outcome { get; } =
        Outcome?.Value != RunOutcome.RUNNING ? Outcome :
            throw new InvalidFieldException("outcome", "Select a completed outcome.");

    /// <summary>
    /// Timestamp paired with the event identifier for stable paging.
    /// </summary>
    public DateTimeOffset? Before { get; } =
        Before.HasValue == Tie.HasValue ? Before?.ToUniversalTime() :
            throw new InvalidFieldException("cursor", "Incomplete history cursor.");

    /// <summary>
    /// First comparable job revision for a scoped detail report.
    /// </summary>
    public Revision? MinRevision
    {
        get;
        init => field = value is { Value: <= 0 } ?
            throw new InvalidFieldException("revision", "Use a committed revision.") : value;
    }

    /// <summary>
    /// Maximum number of returned events per request.
    /// </summary>
    public const int LIMIT = 100;
}
