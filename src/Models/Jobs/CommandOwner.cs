namespace KeepWarm.Models;

/// <summary>
/// Session or agent that owns a pending command.
/// </summary>
public sealed record CommandOwner
{
    /// <summary>
    /// Validates the supplied value without normalizing it.
    /// </summary>
    /// <param name="value">
    /// Session or agent that owns a pending command.
    /// </param>
    public CommandOwner(string? value)
    {
        Value = value != null && (
            (value.StartsWith(SESSION, StringComparison.Ordinal) &&
                ApiToken.IsValid(value[SESSION.Length..])) ||
            (value.StartsWith(AGENT, StringComparison.Ordinal) &&
                AgentName.IsValid(value[AGENT.Length..])))
            ? value : throw new InvalidFieldException("actor", "Invalid command owner.");
    }

    /// <inheritdoc/>
    public override string ToString() => "[redacted]";

    private const string SESSION = "session:";
    private const string AGENT = "agent:";
    /// <summary>
    /// Exact value used for record equality within the command boundary.
    /// </summary>
    internal string Value { get; }
}
