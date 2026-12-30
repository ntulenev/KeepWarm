namespace KeepWarm.Models;

/// <summary>
/// Redacted request definition captured at dispatch, independent of subsequent edits.
/// </summary>
/// <param name="JobId">
/// Stable job identity.
/// </param>
/// <param name="Revision">
/// Committed definition version.
/// </param>
/// <param name="Description">
/// Purpose when scheduled.
/// </param>
/// <param name="Method">
/// Request verb.
/// </param>
/// <param name="Url">
/// Address without query data.
/// </param>
/// <param name="Timeout">
/// Requested deadline.
/// </param>
internal sealed record RecordedRequest(JobId JobId, Revision Revision, Purpose Description,
    RequestVerb Method, RedactedUrl Url, RequestTimeout Timeout)
{
    /// <summary>
    /// Only a committed job revision can appear in history.
    /// </summary>
    public Revision Revision { get; } = Revision.Value > 0 ? Revision :
        throw new InvalidFieldException("revision", "Use a committed revision.");

    /// <summary>
    /// The job identity remains available after removal.
    /// </summary>
    public JobId JobId { get; } = JobId.Value != Guid.Empty ? JobId :
        throw new InvalidFieldException("jobId", "Choose a valid job.");

    /// <summary>
    /// Job purpose at dispatch.
    /// </summary>
    public Purpose Description { get; } = Description ?? throw new ArgumentNullException(nameof(Description));

    /// <summary>
    /// Request location without query data.
    /// </summary>
    public RedactedUrl Url { get; } = Url ?? throw new ArgumentNullException(nameof(Url));

    /// <summary>
    /// HTTP method at dispatch.
    /// </summary>
    public RequestVerb Method { get; } = Method ?? throw new ArgumentNullException(nameof(Method));

    /// <summary>
    /// Timeout at dispatch.
    /// </summary>
    public RequestTimeout Timeout { get; } = Timeout ?? throw new ArgumentNullException(nameof(Timeout));
}
