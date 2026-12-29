namespace KeepWarm.Models;

/// <summary>
/// Trimmed, non-empty job name.
/// </summary>
/// <param name="value">
/// Proposed name.
/// </param>
public sealed class JobName(string? value)
{
    /// <summary>
    /// Canonical display text.
    /// </summary>
    public string Value { get; } = value?.Trim() is { Length: > 0 and <= LIMIT } text
        ? text : throw new InvalidFieldException("name", "Enter 1 to 100 characters.");

    private const int LIMIT = 100;
}
