namespace KeepWarm.Models;

/// <summary>
/// Immutable response expectations and retry limits for one job.
/// </summary>
public sealed record ResponseChecks
{
    /// <summary>
    /// Validates optional assertions before saving or running the job.
    /// </summary>
    /// <param name="expectedCode">
    /// Exact expected HTTP status or any successful status by default.
    /// </param>
    /// <param name="contains">
    /// Required case-sensitive text.
    /// </param>
    /// <param name="jsonPath">
    /// Dotted object property path.
    /// </param>
    /// <param name="jsonValue">
    /// Expected string or scalar representation.
    /// </param>
    /// <param name="slowMs">
    /// Optional response time limit in milliseconds.
    /// </param>
    /// <param name="retries">
    /// Number of additional GET attempts.
    /// </param>
    public ResponseChecks(int? expectedCode = null, string? contains = null, string? jsonPath = null,
        string? jsonValue = null, int? slowMs = null, int retries = 0)
    {
        if ((expectedCode.HasValue && !ResponseStatus.IsValid(expectedCode.Value)) ||
            slowMs is < 1 or > MAX_MS ||
            retries is < 0 or > MAX_RETRIES)
        {
            throw new InvalidFieldException("checks", "Check status, response time and retry limits.");
        }

        if (jsonPath == null != (jsonValue == null) ||
            jsonPath?.Split('.').Any(string.IsNullOrWhiteSpace) == true ||
            contains == "" || new[] { contains, jsonPath, jsonValue }.Any(v =>
                v?.Length > MAX_TEXT || v?.Contains('\0') == true))
        {
            throw new InvalidFieldException("checks", "Enter short text or a complete JSON path and value.");
        }

        ExpectedCode = expectedCode is { } status ? new(status) : null;
        Contains = contains;
        JsonPath = jsonPath;
        JsonValue = jsonValue;
        SlowMs = slowMs;
        Retries = retries;
    }

    /// <summary>
    /// Exact accepted status or the standard 2xx range.
    /// </summary>
    public ResponseStatus? ExpectedCode { get; }

    /// <summary>
    /// Literal text required in a UTF-8 response.
    /// </summary>
    public string? Contains { get; }

    /// <summary>
    /// Dotted property path in a JSON object.
    /// </summary>
    public string? JsonPath { get; }

    /// <summary>
    /// Literal expected scalar at the selected path.
    /// </summary>
    public string? JsonValue { get; }

    /// <summary>
    /// Duration threshold in milliseconds for a slow response failure.
    /// </summary>
    public int? SlowMs { get; }

    /// <summary>
    /// Additional safe attempts within the original timeout.
    /// </summary>
    public int Retries { get; }

    /// <summary>
    /// Classifies a bounded response, including explicitly expected error codes.
    /// </summary>
    /// <param name="status">
    /// Received HTTP status.
    /// </param>
    /// <param name="oversized">
    /// Whether the response exceeded the read limit.
    /// </param>
    /// <param name="matches">
    /// Whether all configured content checks passed.
    /// </param>
    public RunError? Evaluate(ResponseStatus status, bool oversized, bool matches)
    {
        ArgumentNullException.ThrowIfNull(status);
        if (oversized)
        {
            return new(RunError.OVERSIZE);
        }
        var accepted = ExpectedCode != null ? ExpectedCode == status :
            status.Value is >= SUCCESS_START and < REDIRECT_START;
        if (!accepted)
        {
            return new(RunError.HTTP);
        }
        return matches ? null : new(RunError.CONTENT);
    }

    /// <summary>
    /// Permits bounded retries of transient failures for safe requests.
    /// </summary>
    /// <param name="method">
    /// Verb used for this attempt.
    /// </param>
    /// <param name="retries">
    /// Additional attempts already made.
    /// </param>
    /// <param name="status">
    /// Status received on this attempt, if available.
    /// </param>
    /// <param name="error">
    /// Failure for this attempt, if any.
    /// </param>
    public bool CanRetry(RequestVerb method, int retries, ResponseStatus? status,
        RunError? error)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentOutOfRangeException.ThrowIfNegative(retries);
        return method.Value == "GET" && retries < Retries &&
            (error?.Value is RunError.CONNECTION or RunError.DNS ||
            (error?.Value == RunError.HTTP && status?.Value is
                REQUEST_TIMEOUT or BAD_GATEWAY or UNAVAILABLE or GATEWAY_TIMEOUT));
    }

    /// <summary>
    /// Applies the latency limit only to otherwise successful exchanges.
    /// </summary>
    /// <param name="status">
    /// Last HTTP status received.
    /// </param>
    /// <param name="error">
    /// Transport or response error, if any.
    /// </param>
    /// <param name="elapsedMs">
    /// Elapsed time including retries.
    /// </param>
    /// <param name="retries">
    /// Number of additional attempts.
    /// </param>
    public Result Complete(ResponseStatus? status, RunError? error, long elapsedMs,
        int retries)
    {
        if (error == null && status != null && elapsedMs > SlowMs)
        {
            error = new(RunError.SLOW);
        }
        return new(status?.Value, error?.Value, elapsedMs, retries);
    }

    private const int SUCCESS_START = 200;
    private const int REDIRECT_START = 300;
    private const int REQUEST_TIMEOUT = 408;
    private const int BAD_GATEWAY = 502;
    private const int UNAVAILABLE = 503;
    private const int GATEWAY_TIMEOUT = 504;
    private const int MAX_MS = 120000;
    /// <summary>
    /// Maximum additional attempts per scheduled slot.
    /// </summary>
    internal const int MAX_RETRIES = 2;
    private const int MAX_TEXT = 512;
}
