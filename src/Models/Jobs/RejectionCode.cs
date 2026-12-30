namespace KeepWarm.Models;

/// <summary>
/// Known reasons for refusing an operator command.
/// </summary>
public sealed record RejectionCode
{
    private RejectionCode(string value)
    {
        Value = value;
    }

    /// <summary>
    /// Stable reason reported to REST and MCP callers.
    /// </summary>
    public string Value { get; }

    /// <summary>
    /// Another update has already changed the revision.
    /// </summary>
    public static RejectionCode Stale { get; } = new("stale");

    /// <summary>
    /// The requested resource no longer exists.
    /// </summary>
    public static RejectionCode Missing { get; } = new("missing");

    /// <summary>
    /// The caller must supply a revision.
    /// </summary>
    public static RejectionCode RevisionRequired { get; } = new("revision_required");

    /// <summary>
    /// Shortening retention requires explicit confirmation.
    /// </summary>
    public static RejectionCode ConfirmRetention { get; } = new("confirm_retention");

    /// <summary>
    /// Delivery is enabled without an available destination.
    /// </summary>
    public static RejectionCode WebhookMissing { get; } = new("webhook_missing");

    /// <summary>
    /// The key is bound to another command.
    /// </summary>
    public static RejectionCode KeyReused { get; } = new("key_reused");

    /// <summary>
    /// The confirmation is invalid, expired or already used.
    /// </summary>
    public static RejectionCode InvalidConfirmation { get; } = new("invalid_confirmation");

    /// <summary>
    /// The operation would exceed the configured job limit.
    /// </summary>
    public static RejectionCode Limit { get; } = new("limit");

    /// <summary>
    /// A job must be paused and idle before removal.
    /// </summary>
    public static RejectionCode PauseAndWait { get; } = new("pause_and_wait");

    /// <summary>
    /// The operation conflicts with current state.
    /// </summary>
    public static RejectionCode Conflict { get; } = new("conflict");

    /// <summary>
    /// The job or worker is busy.
    /// </summary>
    public static RejectionCode Busy { get; } = new("busy");
}
