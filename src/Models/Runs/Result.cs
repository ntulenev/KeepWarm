namespace KeepWarm.Models;

/// <summary>
/// Final safe result from the transport.
/// </summary>
/// <param name="Code">
/// Status when response headers arrived.
/// </param>
/// <param name="Error">
/// Bounded failure category or null for success.
/// </param>
/// <param name="DurationMs">
/// Elapsed monotonic milliseconds.
/// </param>
/// <param name="Retries">
/// Additional HTTP attempts for the same scheduled slot.
/// </param>
public sealed record Result(
    int? Code,
    string? Error,
    long DurationMs,
    int Retries = 0);
