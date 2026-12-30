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
    string? Outcome,
    string? Trigger,
    int? Code,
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
    /// Validated result class.
    /// </summary>
    public string? Outcome { get; } =
        Outcome is null or RunOutcome.SUCCESS or RunOutcome.FAILURE or
            RunOutcome.SKIPPED or RunOutcome.CANCELLED ? Outcome :
            throw new InvalidFieldException("outcome", "Unknown run outcome.");

    /// <summary>
    /// Validated source of the attempt.
    /// </summary>
    public string? Trigger { get; } =
        Trigger is null or "scheduled" or "manual" ? Trigger :
            throw new InvalidFieldException("trigger", "Use manual or scheduled.");

    /// <summary>
    /// Optional valid HTTP status.
    /// </summary>
    public int? Code { get; } =
        Code is null or (>= MIN_STATUS and <= MAX_STATUS) ? Code :
            throw new InvalidFieldException("code", "Enter an HTTP status from 100 to 599.");

    /// <summary>
    /// Timestamp paired with the event identifier for stable paging.
    /// </summary>
    public DateTimeOffset? Before { get; } =
        Before.HasValue == Tie.HasValue ? Before?.ToUniversalTime() :
            throw new InvalidFieldException("cursor", "Incomplete history cursor.");

    /// <summary>
    /// First comparable job revision for a scoped detail report.
    /// </summary>
    public Revision? MinRevision { get; init; }

    /// <summary>
    /// Maximum number of returned events per request.
    /// </summary>
    public const int LIMIT = 100;
    private const int MIN_STATUS = 100;
    private const int MAX_STATUS = 599;
}
