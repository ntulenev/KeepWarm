namespace KeepWarm.Transport;

/// <summary>
/// Sets or ends a portal maintenance window.
/// </summary>
/// <param name="Portal">
/// Portal name.
/// </param>
/// <param name="Starts">
/// Start time or now.
/// </param>
/// <param name="Ends">
/// Explicit end time. Omit both end and duration to clear.
/// </param>
/// <param name="DurationMinutes">
/// Whole minutes from server acceptance, mutually exclusive with explicit times.
/// </param>
/// <param name="Announce">
/// Publish timing for selected public jobs only.
/// </param>
public sealed record WindowChange(
    string Portal,
    DateTimeOffset? Starts,
    DateTimeOffset? Ends,
    int? DurationMinutes = null,
    bool Announce = false);
