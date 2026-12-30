namespace KeepWarm.Models;

/// <summary>
/// The exact agent name used for account lookup.
/// </summary>
public sealed record AgentName
{
    /// <summary>
    /// Rejects an invalid agent name.
    /// </summary>
    /// <param name="value">
    /// Configured or submitted account name.
    /// </param>
    public AgentName(string? value)
    {
        Value = IsValid(value) ? value! :
            throw new InvalidFieldException("agent", "Invalid agent name.");
    }

    /// <summary>
    /// Checks the name without throwing on malformed input.
    /// </summary>
    /// <param name="value">
    /// Candidate account name.
    /// </param>
    public static bool IsValid(string? value) => AccountName.Valid(value);

    /// <summary>
    /// Case-sensitive account key.
    /// </summary>
    public string Value { get; }
}
