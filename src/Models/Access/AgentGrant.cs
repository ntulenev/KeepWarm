namespace KeepWarm.Models;

/// <summary>
/// A capability granted to a named API agent.
/// </summary>
public sealed record AgentGrant
{
    /// <summary>
    /// Validates the permission before use.
    /// </summary>
    /// <param name="value">
    /// External permission.
    /// </param>
    public AgentGrant(string? value)
    {
        Value = IsValid(value)
            ? value!
            : throw new InvalidFieldException("permission", "Unknown permission.");
    }

    /// <summary>
    /// Checks the configured grant against the supported capabilities.
    /// </summary>
    /// <param name="value">
    /// Configured permission.
    /// </param>
    public static bool IsValid(string? value) => value is "read" or "run" or "manage";

    /// <summary>
    /// Stable spelling used by external adapters.
    /// </summary>
    public string Value { get; }

    /// <summary>
    /// The read permission.
    /// </summary>
    public static AgentGrant Read { get; } = new("read");

    /// <summary>
    /// The run permission.
    /// </summary>
    public static AgentGrant Run { get; } = new("run");

    /// <summary>
    /// The manage permission.
    /// </summary>
    public static AgentGrant Manage { get; } = new("manage");
}
