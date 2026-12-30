namespace KeepWarm.Models;

/// <summary>
/// Final safe result from the transport.
/// </summary>
public sealed record Result
{
    /// <summary>
    /// Validates the final response before it enters the registry.
    /// </summary>
    /// <param name="code">
    /// HTTP status if headers arrived.
    /// </param>
    /// <param name="error">
    /// Bounded error category or null for success.
    /// </param>
    /// <param name="durationMs">
    /// Elapsed milliseconds.
    /// </param>
    /// <param name="retries">
    /// Additional attempts.
    /// </param>
    public Result(int? code, string? error, long durationMs, int retries = 0)
    {
        if (code == null && error == null)
        {
            throw new InvalidFieldException("code", "A successful call needs an HTTP status.");
        }
        Code = code is { } status ? new(status) : null;
        Error = error == null ? null : new(error);
        ArgumentOutOfRangeException.ThrowIfNegative(durationMs);
        ArgumentOutOfRangeException.ThrowIfNegative(retries);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(retries, ResponseChecks.MAX_RETRIES);
        DurationMs = durationMs;
        Retries = retries;
    }

    /// <summary>
    /// Status when response headers arrived.
    /// </summary>
    public ResponseStatus? Code { get; }

    /// <summary>
    /// Failure category, or null for success.
    /// </summary>
    public RunError? Error { get; }

    /// <summary>
    /// Elapsed monotonic milliseconds.
    /// </summary>
    public long DurationMs { get; }

    /// <summary>
    /// Additional HTTP attempts for the same scheduled slot.
    /// </summary>
    public int Retries { get; }

    /// <summary>
    /// Leaf expiry observed on a verified TLS connection, when available.
    /// </summary>
    public DateTimeOffset? CertificateExpires { get; init; }
}
