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
        using var timer = new CancellationTokenSource(TimeSpan.FromSeconds(spec.Timeout.Seconds), _clock);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(token, timer.Token);
        var retries = 0;
        int? code = null;
        string? failure;
        try
        {
            while (true)
            {
                (code, failure) = await OnceAsync(attempt, cts.Token, token);
                if (spec.Payload.Method.Value != "GET" || retries >= checks.Retries ||
                    !(failure is RunError.CONNECTION or RunError.DNS ||
                      (failure == RunError.HTTP && Transient(code))))
                {
                    break;
                }

                await Task.Delay(_backoff, _clock, cts.Token);
                retries++;
            }
        }
        catch (OperationCanceledException)
        {
            failure = token.IsCancellationRequested
                ? RunError.CANCELLED : RunError.TIMEOUT;
        }

        var elapsed = (long)_clock.GetElapsedTime(start).TotalMilliseconds;
        if (failure == null && elapsed > checks.SlowMs)
        {
            failure = RunError.SLOW;
        }

        return new(code, failure, elapsed, retries);
    }

    private static bool Transient(int? code) => code is
        StatusCodes.Status408RequestTimeout or StatusCodes.Status502BadGateway or
        StatusCodes.Status503ServiceUnavailable or StatusCodes.Status504GatewayTimeout;

    private async Task<(int? Code, string? Failure)> OnceAsync(Attempt attempt,
        CancellationToken deadline, CancellationToken stoppingToken)
    {
        var spec = attempt.Job.Spec;
        var checks = spec.Checks;
        int? code = null;
        string? failure = null;
        try
        {
            using var client = _clients.CreateClient(CLIENT);
            using var request = new HttpRequestMessage(
                new HttpMethod(spec.Payload.Method.Value), spec.Target.Address);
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
            if (!ResponseStatus.IsValid(code.Value))
            {
                return (null, RunError.TRANSPORT);
            }

            failure = await ResponseInspector.InspectAsync(response, checks, _cap, deadline);
        }
        catch (OperationCanceledException)
        {
            // Only headers received by this attempt belong to its outcome.
            failure = stoppingToken.IsCancellationRequested ? RunError.CANCELLED : RunError.TIMEOUT;
        }
        catch (HttpRequestException ex)
        {
            failure = ex.GetBaseException() switch
            {
                PolicyException => RunError.POLICY,
                SocketException
                {
                    SocketErrorCode: SocketError.HostNotFound
                    or SocketError.TryAgain or SocketError.NoData
                } => RunError.DNS,
                _ when ex.HttpRequestError == HttpRequestError.NameResolutionError =>
                    RunError.DNS,
                _ when ex.HttpRequestError == HttpRequestError.SecureConnectionError =>
                    RunError.TLS,
                _ when ex.HttpRequestError == HttpRequestError.ConnectionError =>
                    RunError.CONNECTION,
                _ => RunError.TRANSPORT
            };
        }
        catch (Exception)
        {
            failure = RunError.TRANSPORT;
        }
        return (code, failure);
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
