namespace KeepWarm.Transport;

/// <summary>
/// Proposed shared retention policy.
/// </summary>
/// <param name="Days">
/// Requested number of days.
/// </param>
/// <param name="Expected">
/// Previously displayed value.
/// </param>
/// <param name="Confirmed">
/// Approval of permanent deletion.
/// </param>
public sealed record HistoryChange(
    int Days,
    int Expected,
    bool Confirmed);
