namespace KeepWarm.Models;

/// <summary>
/// Stable outcomes shared by reports, history filters and the API.
/// </summary>
public static class RunOutcome
{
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
