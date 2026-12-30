namespace KeepWarm.Models;

/// <summary>
/// Estimated impact of a proposed change to shared history retention.
/// </summary>
public sealed record RetentionPreview
{
    /// <summary>
    /// Captures the row count and cutoff from the same preview.
    /// </summary>
    /// <param name="count">
    /// Number of stored events strictly before the cutoff.
    /// </param>
    /// <param name="cutoff">
    /// Earliest timestamp retained after the change.
    /// </param>
    public RetentionPreview(long count, DateTimeOffset cutoff)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        Count = count;
        Cutoff = cutoff.ToUniversalTime();
    }

    /// <summary>
    /// Estimated number of events that would expire.
    /// </summary>
    public long Count { get; }

    /// <summary>
    /// Inclusive UTC boundary for retained events.
    /// </summary>
    public DateTimeOffset Cutoff { get; }
}
