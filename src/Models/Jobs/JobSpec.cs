namespace KeepWarm.Models;

/// <summary>
/// Complete immutable job configuration.
/// </summary>
/// <param name="Name">
/// Operator label.
/// </param>
/// <param name="Description">
/// Why the request runs.
/// </param>
/// <param name="Target">
/// Validated HTTP endpoint.
/// </param>
/// <param name="Interval">
/// Fixed repeat period.
/// </param>
/// <param name="Timeout">
/// Total deadline.
/// </param>
/// <param name="Enabled">
/// Whether to dispatch on schedule.
/// </param>
/// <param name="Payload">
/// Method and optional request body.
/// </param>
/// <param name="Portal">
/// Portal label.
/// </param>
/// <param name="Checks">
/// Optional assertions and retry policy.
/// </param>
public sealed record JobSpec(
    JobName Name,
    Purpose Description,
    RequestTarget Target,
    ScheduleInterval Interval,
    RequestTimeout Timeout,
    bool Enabled,
    Payload Payload,
    PortalName Portal = default,
    ResponseChecks? Checks = null)
{
    /// <summary>
    /// Validated schedule name.
    /// </summary>
    public JobName Name
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(value));
    } = Name ?? throw new ArgumentNullException(nameof(Name));

    /// <summary>
    /// Reason for keeping the application warm.
    /// </summary>
    public Purpose Description
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(value));
    } = Description ?? throw new ArgumentNullException(nameof(Description));

    /// <summary>
    /// Approved HTTP destination.
    /// </summary>
    public RequestTarget Target
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(value));
    } = Target ?? throw new ArgumentNullException(nameof(Target));

    /// <summary>
    /// Delay between scheduled calls.
    /// </summary>
    public ScheduleInterval Interval
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(value));
    } = Interval ?? throw new ArgumentNullException(nameof(Interval));

    /// <summary>
    /// Time allowed for a request.
    /// </summary>
    public RequestTimeout Timeout
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(value));
    } = Timeout ?? throw new ArgumentNullException(nameof(Timeout));

    /// <summary>
    /// Immutable HTTP request validated together with its retry policy.
    /// </summary>
    public Payload Payload { get; } = Payload
        ?? throw new ArgumentNullException(nameof(Payload));

    /// <summary>
    /// Validated checks with safe defaults.
    /// </summary>
    public ResponseChecks Checks { get; } = Checks?.Retries > 0 && Payload.Method.Value != "GET"
        ? throw new InvalidFieldException("retries", "Only GET jobs can retry.")
        : Checks ?? new();

    /// <summary>
    /// Replaces the request and its response policy as a validated pair.
    /// </summary>
    /// <param name="payload">
    /// HTTP method and body.
    /// </param>
    /// <param name="checks">
    /// Checks and retry policy for this request.
    /// </param>
    /// <returns>
    /// Updated configuration with unchanged scheduling and portal settings.
    /// </returns>
    public JobSpec WithRequest(Payload payload, ResponseChecks checks) =>
        new(Name, Description, Target, Interval, Timeout, Enabled,
            payload, Portal, checks);
}
