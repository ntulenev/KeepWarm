namespace KeepWarm.Models;

/// <summary>
/// Optimistic concurrency token for dashboard policy edits.
/// </summary>
/// <param name="Value">
/// Positive policy revision.
/// </param>
public readonly record struct PublicationVersion(long Value)
{
    /// <summary>
    /// Sequence number of the saved policy.
    /// </summary>
    public long Value { get; } = Value > 0 ? Value :
        throw new InvalidFieldException("version", "Reload the publication settings.");
}
