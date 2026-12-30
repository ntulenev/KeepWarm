namespace KeepWarm.Models;

/// <summary>
/// Committed schedule mutation without editable fields.
/// </summary>
/// <param name="Sequence">
/// Change sequence.
/// </param>
/// <param name="Changed">
/// Commit time.
/// </param>
/// <param name="Actor">
/// Administrator or agent label.
/// </param>
/// <param name="Action">
/// Operation name.
/// </param>
/// <param name="JobId">
/// Schedule identifier.
/// </param>
/// <param name="Revision">
/// Applied or deleted revision.
/// </param>
/// <param name="Detail">
/// Redacted configuration change description.
/// </param>
public sealed record AuditEntry(
    AuditSequence Sequence,
    DateTimeOffset Changed,
    AuditActor Actor,
    AuditAction Action,
    JobId? JobId,
    Revision? Revision,
    string? Detail = null);
