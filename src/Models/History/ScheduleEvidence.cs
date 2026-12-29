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
public sealed record ScheduleEvidence(RunId Id, DateTimeOffset Due, string Outcome,
    string? Reason, DateTimeOffset? Attempt, DateTimeOffset? Success, int Missed);
