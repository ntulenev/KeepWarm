namespace KeepWarm.Models;

/// <summary>
/// Stable outcomes shared by reports, history filters and the API.
/// </summary>
public sealed record RunOutcome
{
    /// <summary>
    /// Validates the external code.
    /// </summary>
    /// <param name="value">
    /// Code supplied by an adapter.
    /// </param>
    public RunOutcome(string? value)
    {
        Value = value != null && Known(value) ? value :
            throw new InvalidFieldException("outcome", "Unrecognized run outcome.");
    }

    /// <summary>
    /// Tests membership in the supported set.
    /// </summary>
    /// <param name="value">
    /// Candidate code.
    /// </param>
    internal static bool Known(string? value) =>
        value is SUCCESS or FAILURE or RUNNING or CANCELLED or SKIPPED;

    /// <summary>
    /// Stable spelling for storage and transport.
    /// </summary>
    public string Value { get; }

    /// <summary>
    /// The request satisfied every configured check.
    /// </summary>
    public const string SUCCESS = "success";

    /// <summary>
    /// The request failed a check or could not complete.
    /// </summary>
    public const string FAILURE = "failure";

    /// <summary>
    /// The worker still owns the claim.
    /// </summary>
    public const string RUNNING = "running";

    /// <summary>
    /// Shutdown interrupted execution.
    /// </summary>
    public const string CANCELLED = "cancelled";

    /// <summary>
    /// The scheduler skipped a due slot.
    /// </summary>
    public const string SKIPPED = "skipped";
}
