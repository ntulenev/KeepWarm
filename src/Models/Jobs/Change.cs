namespace KeepWarm.Models;

/// <summary>
/// One version-conditional operator command.
/// </summary>
public sealed class Change
{
    /// <summary>
    /// Binds a valid operation before it can enter the command gate.
    /// </summary>
    /// <param name="action">
    /// Kind of schedule operation.
    /// </param>
    /// <param name="id">
    /// Job to change, absent for creation.
    /// </param>
    /// <param name="expected">
    /// Revision observed by the caller.
    /// </param>
    /// <param name="draft">
    /// Validated settings for creation or editing.
    /// </param>
    /// <param name="actor">
    /// Authenticated session or agent.
    /// </param>
    /// <param name="fingerprint">
    /// Digest of the exact submitted draft.
    /// </param>
    /// <param name="key">
    /// Retry key for a manual run.
    /// </param>
    /// <param name="confirmation">
    /// One-time approval.
    /// </param>
    /// <param name="typedName">
    /// Unmodified name supplied as proof for an outbound DELETE.
    /// </param>
    /// <param name="actorLabel">
    /// Non-secret principal for the change log.
    /// </param>
    public Change(ScheduleAction action, JobId? id, Revision? expected, JobSpec? draft,
        CommandOwner actor, DraftFingerprint fingerprint, IdempotencyKey? key,
        ConfirmationToken? confirmation, NameProof? typedName, AuditActor actorLabel)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(fingerprint);
        ArgumentNullException.ThrowIfNull(actorLabel);
        ValidateShape(action, id, draft != null);
        if (id == null && expected != null)
        {
            throw new InvalidFieldException("revision", "Omit the revision when creating a job.");
        }

        if (id != null && expected == null)
        {
            throw new RejectedException(RejectionCode.RevisionRequired);
        }

        if (expected is { Value: <= 0 })
        {
            throw new InvalidFieldException("revision", "Use a committed revision.");
        }

        var requiresKey = action.Value == "run";
        if (requiresKey != (key != null))
        {
            throw new InvalidFieldException("idempotencyKey", "Supply a key only for a manual run.");
        }

        Action = action;
        Id = id;
        Expected = expected;
        Draft = draft;
        Actor = actor;
        Fingerprint = fingerprint;
        Key = key;
        Confirmation = confirmation;
        TypedName = typedName;
        ActorLabel = actorLabel;
    }

    /// <summary>
    /// Resolves a legal command against the current job before any side effects.
    /// </summary>
    /// <param name="current">
    /// Selected job, absent for creation or a missing target.
    /// </param>
    public JobSpec Resolve(JobView? current)
    {
        if (current?.Job.Id != Id)
        {
            throw new RejectedException(RejectionCode.Missing);
        }
        if (current?.Job.Revision != Expected)
        {
            throw new RejectedException(RejectionCode.Stale);
        }

        var spec = current?.Job.Spec;
        return Action.Value switch
        {
            "create" or "edit" => Draft!,
            "run" => spec!,
            "pause" when spec is { Enabled: true } => spec with { Enabled = false },
            "resume" when spec is { Enabled: false } => spec with { Enabled = true },
            "remove" when spec is { Enabled: false } && current!.Active == null => spec,
            "remove" => throw new RejectedException(RejectionCode.PauseAndWait),
            _ => throw new RejectedException(RejectionCode.Conflict)
        };
    }

    /// <summary>
    /// Checks the operation before a transport parses a draft.
    /// </summary>
    /// <param name="action">
    /// Requested command.
    /// </param>
    /// <param name="id">
    /// Target job.
    /// </param>
    /// <param name="hasDraft">
    /// Whether the caller supplied job settings.
    /// </param>
    public static void ValidateShape(ScheduleAction action, JobId? id, bool hasDraft)
    {
        ArgumentNullException.ThrowIfNull(action);
        var creating = action.Value == "create";
        var needsDraft = action.Value is "create" or "edit";
        if (creating != (id == null) || needsDraft != hasDraft ||
            (id is { Value: var value } && value == Guid.Empty))
        {
            throw new InvalidFieldException("action", "Check action, id and draft.");
        }
    }

    /// <summary>
    /// Kind of schedule operation.
    /// </summary>
    public ScheduleAction Action { get; }

    /// <summary>
    /// Job to change, absent for creation.
    /// </summary>
    public JobId? Id { get; }

    /// <summary>
    /// Revision observed by the caller.
    /// </summary>
    public Revision? Expected { get; }

    /// <summary>
    /// Validated settings for creation or editing.
    /// </summary>
    public JobSpec? Draft { get; }

    /// <summary>
    /// Authenticated session or agent.
    /// </summary>
    public CommandOwner Actor { get; }

    /// <summary>
    /// Digest of the exact submitted draft.
    /// </summary>
    public DraftFingerprint Fingerprint { get; }

    /// <summary>
    /// Retry key for a manual run.
    /// </summary>
    public IdempotencyKey? Key { get; }

    /// <summary>
    /// One-time approval.
    /// </summary>
    public ConfirmationToken? Confirmation { get; }

    /// <summary>
    /// Unmodified name supplied as proof for an outbound DELETE.
    /// </summary>
    public NameProof? TypedName { get; }

    /// <summary>
    /// Non-secret principal for the change log.
    /// </summary>
    public AuditActor ActorLabel { get; }
}
