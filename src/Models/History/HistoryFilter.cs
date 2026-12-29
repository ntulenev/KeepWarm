using System.Collections.Immutable;

namespace KeepWarm.Models;

/// <summary>
/// Validated history selection.
/// </summary>
/// <param name="Period">
/// UTC bounds.
/// </param>
/// <param name="Job">
/// Optional job filter.
/// </param>
/// <param name="Run">
/// Optional single record.
/// </param>
/// <param name="Outcome">
/// Outcome to include.
/// </param>
/// <param name="Trigger">
/// Manual or scheduled.
/// </param>
/// <param name="Code">
/// Exact status.
/// </param>
/// <param name="Before">
/// Exclusive cursor timestamp.
/// </param>
/// <param name="Tie">
/// Identifier at the cursor.
/// </param>
public sealed record HistoryFilter(
    Period Period,
    JobId? Job,
    RunId? Run,
    string? Outcome,
    string? Trigger,
    int? Code,
    DateTimeOffset? Before,
    Guid? Tie)
{
    /// <summary>
    /// Maximum number of returned events per request.
    /// </summary>
    public const int PageSize = 100;
}
