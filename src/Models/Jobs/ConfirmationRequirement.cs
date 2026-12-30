namespace KeepWarm.Models;

/// <summary>
/// Operator proof needed before changing or dispatching a schedule.
/// </summary>
public sealed record ConfirmationRequirement
{
    private ConfirmationRequirement(bool required, JobName? name)
    {
        Required = required;
        Name = name;
    }

    /// <summary>
    /// Determines the proof for this action and the effective request.
    /// </summary>
    /// <param name="action">
    /// Operation requested by the caller.
    /// </param>
    /// <param name="spec">
    /// Effective settings after resolving the operation.
    /// </param>
    public static ConfirmationRequirement For(ScheduleAction action, JobSpec spec)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(spec);
        var removal = action.Value == "remove";
        var method = spec.Payload.Method.Value;
        var required = removal || (method != "GET" && (spec.Enabled || action.Value == "run"));
        return new(required, required && !removal && method == "DELETE" ? spec.Name : null);
    }

    /// <summary>
    /// Checks the name supplied with a valid challenge.
    /// </summary>
    /// <param name="answer">
    /// Name entered by the operator.
    /// </param>
    public void Validate(NameProof? answer)
    {
        if (Name != null && answer?.Matches(Name) != true)
        {
            throw new InvalidFieldException("typedName", "Type the exact job name.");
        }
    }

    /// <summary>
    /// Whether this action needs an explicit confirmation.
    /// </summary>
    public bool Required { get; }

    /// <summary>
    /// Exact name required for a destructive call, if any.
    /// </summary>
    public JobName? Name { get; }
}
