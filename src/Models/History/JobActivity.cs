using System.Collections.Immutable;

namespace KeepWarm.Models;

/// <summary>
/// Bounded recent activity for the visible jobs.
/// </summary>
/// <param name="Marks">
/// Recent redacted events.
/// </param>
public sealed record JobActivity(ImmutableArray<Run> Marks)
{
    /// <summary>
    /// Maximum number of recent marks displayed per job.
    /// </summary>
    public const int LIMIT = 20;
}
