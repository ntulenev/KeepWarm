namespace KeepWarm.Models;

/// <summary>
/// Shared certificate and response-time warning thresholds.
/// </summary>
public sealed record RiskPolicy
{
    /// <summary>
    /// Validates the complete policy before it becomes visible.
    /// </summary>
    /// <param name="revision">
    /// Optimistic concurrency token.
    /// </param>
    /// <param name="warningDays">
    /// Certificate renewal warning window in days.
    /// </param>
    /// <param name="criticalDays">
    /// Urgent renewal window inside the warning window.
    /// </param>
    /// <param name="slowChecks">
    /// Number of consecutive slow scheduled checks required.
    /// </param>
    public RiskPolicy(Revision revision, int warningDays, int criticalDays, int slowChecks)
    {
        Revision = revision.Value > 0 ? revision :
            throw new InvalidFieldException("revision", "Choose a saved policy.");
        WarningDays = warningDays is >= MIN_WARNING and <= MAX_WARNING ? warningDays :
            throw new InvalidFieldException("warningDays", "Use 2 to 365 days.");
        CriticalDays = criticalDays > 0 && criticalDays < warningDays ? criticalDays :
            throw new InvalidFieldException("criticalDays", "Use a positive value below the warning window.");
        SlowChecks = slowChecks is >= MIN_CHECKS and <= MAX_CHECKS ? slowChecks :
            throw new InvalidFieldException("slowChecks", "Use 2 to 10 checks.");
    }

    /// <summary>
    /// Version of the shared thresholds.
    /// </summary>
    public Revision Revision { get; }

    /// <summary>
    /// Days before expiry when the first warning appears.
    /// </summary>
    public int WarningDays { get; }

    /// <summary>
    /// Days before expiry when renewal becomes urgent.
    /// </summary>
    public int CriticalDays { get; }

    /// <summary>
    /// Required consecutive slow scheduled successes.
    /// </summary>
    public int SlowChecks { get; }

    private const int MIN_WARNING = 2;
    private const int MAX_WARNING = 365;
    private const int MIN_CHECKS = 2;
    private const int MAX_CHECKS = 10;
}
