namespace KeepWarm.Models;

/// <summary>
/// One version-conditional operator command.
/// </summary>
/// <param name="Action">
/// Operation name.
/// </param>
/// <param name="Id">
/// Existing job key.
/// </param>
/// <param name="Expected">
/// Expected version.
/// </param>
/// <param name="Draft">
/// Proposed settings.
/// </param>
/// <param name="Actor">
/// Session or agent identity.
/// </param>
/// <param name="Fingerprint">
/// Digest of the submitted draft.
/// </param>
/// <param name="Key">
/// Manual idempotency key.
/// </param>
/// <param name="Confirmation">
/// One-time challenge answer.
/// </param>
/// <param name="TypedName">
/// Name typed to authorize outbound deletion.
/// </param>
/// <param name="ActorLabel">
/// Non-secret principal for the change log.
/// </param>
public sealed record Change(
    ScheduleAction Action,
    JobId? Id,
    Revision? Expected,
    JobSpec? Draft,
    CommandOwner Actor,
    DraftFingerprint Fingerprint,
    IdempotencyKey? Key,
    ConfirmationToken? Confirmation,
    string? TypedName,
    AuditActor ActorLabel);
