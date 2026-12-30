namespace KeepWarm.Models;

/// <summary>
/// Requires explicit approval of one exact operation.
/// </summary>
/// <param name="challenge">
/// One-time credential.
/// </param>
/// <param name="action">
/// Operation awaiting confirmation.
/// </param>
/// <param name="spec">
/// Proposed job settings.
/// </param>
public sealed class ConfirmationException(ConfirmationToken challenge, ScheduleAction action, JobSpec spec)
    : Exception("Confirmation required")
{
    /// <summary>
    /// One-time token.
    /// </summary>
    public ConfirmationToken Challenge { get; } = challenge;
    /// <summary>
    /// Requested command.
    /// </summary>
    public ScheduleAction Action { get; } = action;
    /// <summary>
    /// Proposed configuration to summarize safely.
    /// </summary>
    public JobSpec Spec { get; } = spec;
}
