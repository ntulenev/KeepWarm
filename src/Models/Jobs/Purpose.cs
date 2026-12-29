namespace KeepWarm.Models;

/// <summary>
/// A human-readable reason for a scheduled request.
/// </summary>
public sealed record Purpose
{
    /// <summary>
    /// Validates the description input.
    /// </summary>
    /// <param name="value">
    /// Proposed text.
    /// </param>
    public Purpose(string? value)
    {
        Value = value?.Trim() is { Length: > 0 and <= LIMIT } text && !text.Contains(char.MinValue)
            ? text : throw new InvalidFieldException("description", "Enter 1 to 500 characters without NUL.");
    }

    /// <summary>
    /// Validated text.
    /// </summary>
    public string Value { get; }

    private const int LIMIT = 500;
}
