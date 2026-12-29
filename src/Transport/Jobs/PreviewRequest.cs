namespace KeepWarm.Transport;

/// <summary>
/// Non-mutating preview of starts for selected jobs or a draft.
/// </summary>
/// <param name="Ids">
/// Ordered resume targets or the identifier of the job being edited.
/// </param>
/// <param name="Draft">
/// Optional proposed settings.
/// </param>
public sealed record PreviewRequest(Guid[]? Ids, Draft? Draft);
