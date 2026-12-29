namespace KeepWarm.Models;

/// <summary>
/// One version-conditional operator command.
/// </summary>
/// <param name="Action">
/// Operation name.
/// </param>
/// <param name="Id">
/// Existing job key.
/// </param>
/// <param name="Expected">
/// Expected version.
/// </param>
/// <param name="Draft">
/// Proposed settings.
/// </param>
public sealed record Change(
    string Action,
    JobId? Id,
    Revision? Expected,
    JobSpec? Draft);
