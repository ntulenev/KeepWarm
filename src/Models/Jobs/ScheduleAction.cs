namespace KeepWarm.Models;

/// <summary>
/// One operator command on a schedule.
/// </summary>
public sealed record ScheduleAction
{
    /// <summary>
    /// Accepts only executable schedule operations.
    /// </summary>
    /// <param name="value">
    /// Operation requested by an operator or agent.
    /// </param>
    public ScheduleAction(string? value)
    {
        Value = value is "create" or "edit" or "pause" or "resume" or "remove" or "run"
            ? value : throw new InvalidFieldException("action", "Unknown job operation.");
    }

    /// <summary>
    /// The command name used in the audit log and confirmations.
    /// </summary>
    public string Value { get; }
}
