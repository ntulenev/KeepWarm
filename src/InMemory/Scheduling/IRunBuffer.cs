using System.Collections.Immutable;

using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;

namespace KeepWarm.InMemory;

/// <summary>
/// Retains a bounded recent tail alongside the writer backlog.
/// </summary>
internal interface IRunBuffer : IPendingMetrics
{
    /// <summary>
    /// Start of the retained process tail.
    /// </summary>
    DateTimeOffset Coverage { get; }

    /// <summary>
    /// Shared retention policy under the registry lock.
    /// </summary>
    Retention Policy { get; set; }

    /// <summary>
    /// Captures the current recent tail.
    /// </summary>
    ImmutableArray<Run> Read();

    /// <summary>
    /// Enqueues one redacted observation and accounts for overflow.
    /// </summary>
    /// <param name="run">
    /// Completed or skipped event.
    /// </param>
    void Append(Run run);

    /// <summary>
    /// Drops events that have left retention.
    /// </summary>
    /// <param name="cutoff">
    /// Oldest retained observation.
    /// </param>
    void Expire(DateTimeOffset cutoff);
}
