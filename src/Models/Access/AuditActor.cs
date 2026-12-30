namespace KeepWarm.Models;

/// <summary>
/// Non-secret label for the principal responsible for a change.
/// </summary>
public sealed record AuditActor
{
    /// <summary>
    /// Reads a system, administrator or agent audit label.
    /// </summary>
    /// <param name="value">
    /// Label from a trusted identity or change record.
    /// </param>
    public AuditActor(string? value)
    {
        if (value != SYSTEM && !Named(value, ADMIN) && !Named(value, AGENT))
        {
            throw new InvalidFieldException("actor", "Invalid change author.");
        }

        Value = value!;
    }

    /// <summary>
    /// Builds the audit label for an authenticated operator.
    /// </summary>
    /// <param name="login">
    /// Administrator account.
    /// </param>
    public static AuditActor ForAdmin(AdminLogin login)
    {
        ArgumentNullException.ThrowIfNull(login);
        return new(ADMIN + login.Value);
    }

    /// <summary>
    /// Builds the audit label for an authenticated agent.
    /// </summary>
    /// <param name="agent">
    /// Token owner.
    /// </param>
    public static AuditActor ForAgent(AgentName agent)
    {
        ArgumentNullException.ThrowIfNull(agent);
        return new(AGENT + agent.Value);
    }

    private static bool Named(string? label, string prefix) =>
        label != null && label.StartsWith(prefix, StringComparison.Ordinal) &&
        AccountName.Valid(label[prefix.Length..]);

    /// <summary>
    /// Stable public audit label.
    /// </summary>
    public string Value { get; }

    /// <summary>
    /// An operation initiated by the service itself.
    /// </summary>
    public static AuditActor System { get; } = new(SYSTEM);

    private const string SYSTEM = "system";
    private const string ADMIN = "admin:";
    private const string AGENT = "agent:";
}
