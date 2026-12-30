using KeepWarm.Models;

namespace KeepWarm.Logic;

/// <summary>
/// Binds an approval or receipt without retaining credentials or the job payload.
/// </summary>
/// <param name="Action">
/// Kind of schedule operation.
/// </param>
/// <param name="Id">
/// Job to change, absent for creation.
/// </param>
/// <param name="Expected">
/// Revision observed by the caller.
/// </param>
/// <param name="Actor">
/// Authenticated session or agent.
/// </param>
/// <param name="Fingerprint">
/// Digest of the exact submitted draft.
/// </param>
/// <param name="Key">
/// Retry key for a manual run.
/// </param>
/// <param name="ActorLabel">
/// Non-secret principal for the change log.
/// </param>
internal sealed record CommandIdentity(
    ScheduleAction Action,
    JobId? Id,
    Revision? Expected,
    CommandOwner Actor,
    DraftFingerprint Fingerprint,
    IdempotencyKey? Key,
    AuditActor ActorLabel);
