namespace KeepWarm.Models;

/// <summary>
/// Provider acknowledgement for an attempted delivery.
/// </summary>
public sealed record DeliveryOutcome
{
    /// <summary>
    /// Validates the outcome before use.
    /// </summary>
    /// <param name="value">
    /// External outcome.
    /// </param>
    public DeliveryOutcome(string? value)
    {
        Value = value is "accepted" or "rejected" or "unknown"
            ? value
            : throw new InvalidFieldException("outcome", "Unknown outcome.");
    }

    /// <summary>
    /// Stable spelling used by external adapters.
    /// </summary>
    public string Value { get; }

    /// <summary>
    /// The accepted outcome.
    /// </summary>
    public static DeliveryOutcome Accepted { get; } = new("accepted");

    /// <summary>
    /// The rejected outcome.
    /// </summary>
    public static DeliveryOutcome Rejected { get; } = new("rejected");

    /// <summary>
    /// The unknown outcome.
    /// </summary>
    public static DeliveryOutcome Unknown { get; } = new("unknown");
}
