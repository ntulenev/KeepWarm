using System.Collections.Immutable;

namespace KeepWarm.Models;

/// <summary>
/// Nonempty chart bucket grouped by UTC boundary.
/// </summary>
/// <param name="Key">
/// Unix bucket index.
/// </param>
/// <param name="Success">
/// Completed successfully.
/// </param>
/// <param name="Failed">
/// Failed attempts.
/// </param>
/// <param name="Skipped">
/// Suppressed starts.
/// </param>
public sealed record Bucket(
    long Key,
    int Success,
    int Failed,
    int Skipped);
