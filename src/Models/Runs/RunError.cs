namespace KeepWarm.Models;

/// <summary>
/// Stable error codes recorded for completed attempts.
/// </summary>
public sealed record RunError
{
    /// <summary>
    /// Validates the external code.
    /// </summary>
    /// <param name="value">
    /// Code supplied by an adapter.
    /// </param>
    public RunError(string? value)
    {
        Value = value != null && Known(value) ? value :
            throw new InvalidFieldException("runError", "Unrecognized run error.");
    }

    /// <summary>
    /// Tests membership in the supported set.
    /// </summary>
    /// <param name="value">
    /// Candidate code.
    /// </param>
    internal static bool Known(string? value) =>
        value is CONNECTION or DNS or HTTP or TIMEOUT or CANCELLED or SLOW or OVERSIZE or
            CONTENT or POLICY or TLS or TRANSPORT or UNSPECIFIED;

    /// <summary>
    /// Stable spelling for storage and transport.
    /// </summary>
    public string Value { get; }

    /// <summary>
    /// The destination connection failed.
    /// </summary>
    public const string CONNECTION = "connection";

    /// <summary>
    /// Name resolution failed.
    /// </summary>
    public const string DNS = "dns";

    /// <summary>
    /// The status did not match the configured expectation.
    /// </summary>
    public const string HTTP = "http";

    /// <summary>
    /// The shared request deadline expired.
    /// </summary>
    public const string TIMEOUT = "timeout";

    /// <summary>
    /// The host cancelled execution.
    /// </summary>
    public const string CANCELLED = "cancelled";

    /// <summary>
    /// Elapsed time exceeded the response time limit.
    /// </summary>
    public const string SLOW = "slow";

    /// <summary>
    /// The response exceeded the size limit.
    /// </summary>
    public const string OVERSIZE = "response_limit";

    /// <summary>
    /// The body failed a text or JSON check.
    /// </summary>
    public const string CONTENT = "content";

    /// <summary>
    /// The network policy refused the destination.
    /// </summary>
    public const string POLICY = "policy";

    /// <summary>
    /// The secure connection failed.
    /// </summary>
    public const string TLS = "tls";

    /// <summary>
    /// The HTTP transport failed for another reason.
    /// </summary>
    public const string TRANSPORT = "transport";

    /// <summary>
    /// Historical failure with no recorded cause.
    /// </summary>
    public const string UNSPECIFIED = "unspecified";
}
