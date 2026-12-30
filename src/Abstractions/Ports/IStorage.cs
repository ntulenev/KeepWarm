using KeepWarm.Models;

namespace KeepWarm.Abstractions.Ports;

/// <summary>
/// Durable version-checked configuration storage.
/// </summary>
public interface IStorage
{
    /// <summary>
    /// Opens the catalogue at startup.
    /// </summary>
    /// <param name="token">
    /// Host cancellation.
    /// </param>
    /// <returns>
    /// Persisted definitions.
    /// </returns>
    Task<IReadOnlyList<Definition>> LoadAsync(CancellationToken token);

    /// <summary>
    /// Inserts, replaces or deletes one configuration conditionally.
    /// </summary>
    /// <param name="actor">
    /// Non-secret principal.
    /// </param>
    /// <param name="action">
    /// Type of mutation.
    /// </param>
    /// <param name="before">
    /// Expected version or null on creation.
    /// </param>
    /// <param name="after">
    /// Replacement or null on removal.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    /// <returns>
    /// Whether the change committed.
    /// </returns>
    Task<bool> CommitAsync(Definition? before, Definition? after,
        AuditActor actor, AuditAction action, CancellationToken token);

    /// <summary>
    /// Reads recent committed schedule changes.
    /// </summary>
    /// <param name="before">
    /// Exclusive change number.
    /// </param>
    /// <param name="token">
    /// Cancellation.
    /// </param>
    /// <returns>
    /// Newest first.
    /// </returns>
    Task<IReadOnlyList<AuditEntry>> ChangesAsync(AuditSequence? before, CancellationToken token);

    /// <summary>
    /// Atomically inserts a set of paused definitions and their audit records.
    /// </summary>
    /// <param name="jobs">
    /// New paused schedules.
    /// </param>
    /// <param name="actor">
    /// Account responsible.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    /// <returns>
    /// False on a uniqueness conflict.
    /// </returns>
    Task<bool> ImportAsync(IReadOnlyList<Definition> jobs, AuditActor actor, CancellationToken token);
}
