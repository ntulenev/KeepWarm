namespace KeepWarm.Models;

/// <summary>
/// Trimmed, non-empty job description.
/// </summary>
/// <param name="value">
/// Proposed description.
/// </param>
public sealed class Purpose(string? value)
{
    /// <summary>
    /// Canonical display text.
    /// </summary>
    public string Value { get; } = value?.Trim() is { Length: > 0 and <= LIMIT } text
        ? text : throw new InvalidFieldException("description", "Enter 1 to 500 characters.");

    private const int LIMIT = 500;
}
