namespace KeepWarm.Models;

/// <summary>
/// A schedule name trimmed for display and uniqueness.
/// </summary>
public sealed record JobName
{
    /// <summary>
    /// Validates the name input.
    /// </summary>
    /// <param name="value">
    /// Proposed text.
    /// </param>
    public JobName(string? value)
    {
        Value = value?.Trim() is { Length: > 0 and <= LIMIT } text && !text.Contains(char.MinValue)
            ? text : throw new InvalidFieldException("name", "Enter 1 to 100 characters without NUL.");
    }

    /// <summary>
    /// Validated text.
    /// </summary>
    public string Value { get; }

    /// <summary>
    /// Maximum length of a stored name and its exact confirmation.
    /// </summary>
    internal const int LIMIT = 100;
}
