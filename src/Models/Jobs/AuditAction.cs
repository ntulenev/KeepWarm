namespace KeepWarm.Models;

/// <summary>
/// Category of a persisted configuration change.
/// </summary>
public sealed record AuditAction
{
    /// <summary>
    /// Accepts only persisted change categories.
    /// </summary>
    /// <param name="value">
    /// Action recorded with the change.
    /// </param>
    public AuditAction(string? value)
    {
        Value = value is "create" or "edit" or "pause" or "resume" or "remove" or
            "import" or "retention" or "maintenance" or "notifications" or "publication" or "risks"
            ? value : throw new InvalidFieldException("action", "Unknown audit action.");
    }

    /// <summary>
    /// The recorded change category.
    /// </summary>
    public string Value { get; }
}
