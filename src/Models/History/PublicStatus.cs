namespace KeepWarm.Models;

/// <summary>
/// A health state safe for visitors without the underlying diagnostic.
/// </summary>
public sealed record PublicStatus
{
    /// <summary>
    /// Admits only public status labels.
    /// </summary>
    /// <param name="value">
    /// Schedule health.
    /// </param>
    public PublicStatus(string value)
    {
        Value = value is "healthy" or "paused" or "maintenance" or "unknown" or "overdue" or "degraded"
            ? value : throw new InvalidFieldException("status", "Unknown public status.");
    }

    /// <summary>
    /// Public health label.
    /// </summary>
    public string Value { get; }
}
