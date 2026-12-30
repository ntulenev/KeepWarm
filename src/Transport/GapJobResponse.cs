namespace KeepWarm.Transport;

/// <summary>
/// One schedule with potential slots in the selected interruption.
/// </summary>
/// <param name="JobId">
/// Identifier at recovery.
/// </param>
/// <param name="Name">
/// Historical job label.
/// </param>
/// <param name="Portal">
/// Historical portal.
/// </param>
/// <param name="First">
/// First potential slot in the selected range.
/// </param>
/// <param name="Count">
/// Potential scheduled checks outside known maintenance.
/// </param>
public sealed record GapJobResponse(Guid JobId, string Name, string Portal,
    DateTimeOffset First, int Count);
