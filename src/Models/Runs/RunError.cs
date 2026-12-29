namespace KeepWarm.Models;

/// <summary>
/// Stable error codes recorded for completed attempts.
/// </summary>
public static class RunError
{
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
}
