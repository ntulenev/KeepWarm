namespace KeepWarm.Models;

/// <summary>
/// Last recorded scheduled slot and retained evidence for the current target.
/// </summary>
/// <param name="Id">
/// Latest scheduled event, ordered by due time.
/// </param>
/// <param name="Due">
/// Time the slot was due.
/// </param>
/// <param name="Outcome">
/// Recorded outcome of that slot.
/// </param>
/// <param name="Reason">
/// Safe error or skip classification.
/// </param>
/// <param name="Attempt">
/// Start of the last recorded scheduled request.
/// </param>
/// <param name="Success">
/// Completion of the most recent successful scheduled request.
/// </param>
/// <param name="Missed">
/// Consecutive unexpected skips since the last attempt or maintenance slot.
/// </param>
public sealed record ScheduleEvidence(RunId Id, DateTimeOffset Due, RunOutcome Outcome,
    EvidenceReason? Reason, DateTimeOffset? Attempt, DateTimeOffset? Success, int Missed)
{
    private static int Nonnegative(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        return count;
    }

    /// <summary>
    /// Count of consecutive missed slots.
    /// </summary>
    public int Missed
    {
        get;
        init => field = Nonnegative(value);
    } = Nonnegative(Missed);

    /// <summary>
    /// Status recorded for the slot.
    /// </summary>
    public RunOutcome Outcome
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(value));
    } = Outcome ?? throw new ArgumentNullException(nameof(Outcome));

    /// <summary>
    /// Revision owning the last observed slot.
    /// </summary>
    public Revision SlotRevision { get; init; } = new(1);

    /// <summary>
    /// Outcome of the last scheduled request, even if a newer slot was skipped.
    /// </summary>
    public RunOutcome? AttemptOutcome { get; init; }

    /// <summary>
    /// Diagnostic for the last scheduled request.
    /// </summary>
    public RunError? AttemptReason { get; init; }
}
