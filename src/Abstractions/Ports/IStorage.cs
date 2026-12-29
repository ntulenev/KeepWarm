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
    Task<bool> CommitAsync(Definition? before, Definition? after, CancellationToken token);
}
