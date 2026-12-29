using System.Net.Sockets;

using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;

using Microsoft.Extensions.Options;

namespace KeepWarm.Outbound;

/// <summary>
/// Runs a check and any permitted GET retries under one deadline.
/// </summary>
internal sealed class Executor : IExecutor
{
    /// <summary>
    /// Captures the configured HTTP client factory and limits.
    /// </summary>
    /// <param name="clients">
    /// Managed clients.
    /// </param>
    /// <param name="options">
    /// Deployment bounds.
    /// </param>
    /// <param name="clock">
    /// Monotonic time source.
    /// </param>
    public Executor(IHttpClientFactory clients, IOptions<Limits> options,
        TimeProvider clock)
    {
        _clients = clients;
        _cap = options.Value.ResponseBytes;
        _clock = clock;
    }

    /// <inheritdoc/>
    public async Task<Result> SendAsync(Attempt attempt, CancellationToken token)
    {
        var start = _clock.GetTimestamp();
        var spec = attempt.Job.Spec;
        var checks = spec.Checks;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        cts.CancelAfter(TimeSpan.FromSeconds(spec.Timeout.Seconds));
        var retries = 0;
        int? code = null;
        string? failure;
        try
        {
            while (true)
            {
                (code, failure) = await OnceAsync(attempt, cts.Token);
                if (spec.Payload.Method != "GET" || retries >= checks.Retries ||
                    !(failure is "connection" or "dns" || (failure == "http" && Transient(code))))
                {
                    break;
                }

                await Task.Delay(_backoff, _clock, cts.Token);
                retries++;
            }
        }
        catch (OperationCanceledException)
        {
            failure = token.IsCancellationRequested ? "cancelled" : "timeout";
        }

        var elapsed = (long)_clock.GetElapsedTime(start).TotalMilliseconds;
        if (failure == null && elapsed > checks.SlowMs)
        {
            failure = "slow";
        }

        return new(code, failure, elapsed, retries);
    }

    private static bool Transient(int? code) => code is
        StatusCodes.Status408RequestTimeout or StatusCodes.Status502BadGateway or
        StatusCodes.Status503ServiceUnavailable or StatusCodes.Status504GatewayTimeout;

    private async Task<(int? Code, string? Failure)> OnceAsync(Attempt attempt, CancellationToken deadline)
    {
        var spec = attempt.Job.Spec;
        var checks = spec.Checks;
        int? code = null;
        string? failure = null;
        try
        {
            using var client = _clients.CreateClient(CLIENT);
            using var request = new HttpRequestMessage(
                new HttpMethod(spec.Payload.Method), spec.Target.Address);
            if (spec.Payload.Body != null)
            {
                request.Content = new StringContent(spec.Payload.Body,
                    System.Text.Encoding.UTF8, spec.Payload.ContentType);
            }

            request.Headers.ConnectionClose = true;
            request.Headers.Add("X-KeepWarm-Run", attempt.Id.Value.ToString());
            using var response = await client.SendAsync(request,
                HttpCompletionOption.ResponseHeadersRead, deadline);
            code = (int)response.StatusCode;
            using var body = await response.Content.ReadAsStreamAsync(deadline);
            const int chunk = 16 * 1024;
            using var capture = checks.Contains != null || checks.JsonPath != null ? new MemoryStream() : null;
            var buffer = new byte[chunk];
            long total = 0;
            while (await body.ReadAsync(buffer, deadline) is var read && read > 0)
            {
                total += read;
                if (total <= _cap)
                {
                    capture?.Write(buffer, 0, read);
                    continue;
                }

                failure = "response_limit";
                break;
            }
            if (checks.ExpectedCode is { } expected ? code != expected : !response.IsSuccessStatusCode)
            {
                failure ??= "http";
            }
            else if (failure == null && capture != null && !Matches(capture, checks))
            {
                failure = "content";
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (HttpRequestException ex)
        {
            failure = ex.GetBaseException() switch
            {
                PolicyException => "policy",
                SocketException
                {
                    SocketErrorCode: SocketError.HostNotFound
                    or SocketError.TryAgain or SocketError.NoData
                } => "dns",
                _ when ex.HttpRequestError == HttpRequestError.NameResolutionError => "dns",
                _ when ex.HttpRequestError == HttpRequestError.SecureConnectionError => "tls",
                _ when ex.HttpRequestError == HttpRequestError.ConnectionError => "connection",
                _ => "transport"
            };
        }
        catch (Exception) { failure = "transport"; }
        return (code, failure);
    }

    private static bool Matches(MemoryStream stream, ResponseChecks checks)
    {
        var data = stream.GetBuffer().AsMemory(0, checked((int)stream.Length));
        if (checks.Contains != null && !System.Text.Encoding.UTF8.GetString(data.Span)
            .Contains(checks.Contains, StringComparison.Ordinal))
        {
            return false;
        }

        if (checks.JsonPath == null)
        {
            return true;
        }

        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(data);
            var value = document.RootElement;
            foreach (var part in checks.JsonPath.Split('.'))
            {
                if (value.ValueKind != System.Text.Json.JsonValueKind.Object || !value.TryGetProperty(part, out value))
                {
                    return false;
                }
            }

            return value.ValueKind switch
            {
                System.Text.Json.JsonValueKind.String => value.GetString() == checks.JsonValue,
                System.Text.Json.JsonValueKind.Object or System.Text.Json.JsonValueKind.Array => false,
                System.Text.Json.JsonValueKind.Undefined => throw new NotImplementedException(),
                System.Text.Json.JsonValueKind.Number => throw new NotImplementedException(),
                System.Text.Json.JsonValueKind.True => throw new NotImplementedException(),
                System.Text.Json.JsonValueKind.False => throw new NotImplementedException(),
                System.Text.Json.JsonValueKind.Null => throw new NotImplementedException(),
                _ => value.GetRawText() == checks.JsonValue
            };
        }
        catch (System.Text.Json.JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// Named client restricted to managed scheduler traffic.
    /// </summary>
    internal const string CLIENT = "scheduler";
    private static readonly TimeSpan _backoff = TimeSpan.FromMilliseconds(250);
    private readonly IHttpClientFactory _clients;
    private readonly TimeProvider _clock;
    private readonly int _cap;
}
