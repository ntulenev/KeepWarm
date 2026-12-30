namespace KeepWarm.Models;

/// <summary>
/// Reporting schedule for one notification digest.
/// </summary>
public sealed record DigestCadence
{
    /// <summary>
    /// Validates the cadence before use.
    /// </summary>
    /// <param name="value">
    /// External cadence.
    /// </param>
    public DigestCadence(string? value)
    {
        Value = value is "daily" or "weekly"
            ? value
            : throw new InvalidFieldException("cadence", "Unknown cadence.");
    }

    /// <summary>
    /// Stable spelling used by external adapters.
    /// </summary>
    public string Value { get; }

    /// <summary>
    /// The daily cadence.
    /// </summary>
    public static DigestCadence Daily { get; } = new("daily");

    /// <summary>
    /// The weekly cadence.
    /// </summary>
    public static DigestCadence Weekly { get; } = new("weekly");
}
