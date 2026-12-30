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
        var certificate = new CertificateCapture();
        ResponseStatus? code = null;
        RunError? failure;
        try
        {
            while (true)
            {
                (code, failure) = await OnceAsync(attempt, certificate, cts.Token, token);
                if (!checks.CanRetry(spec.Payload.Method, retries, code, failure))
                {
                    break;
                }

                await Task.Delay(_backoff, _clock, cts.Token);
                retries++;
            }
        }
        catch (OperationCanceledException)
        {
            failure = new(token.IsCancellationRequested
                ? RunError.CANCELLED : RunError.TIMEOUT);
        }

        var elapsed = (long)_clock.GetElapsedTime(start).TotalMilliseconds;
        return checks.Complete(code, failure, elapsed, retries) with
        {
            CertificateExpires = certificate.Expires
        };
    }

    private async Task<(ResponseStatus? Code, RunError? Failure)> OnceAsync(Attempt attempt,
        CertificateCapture certificate, CancellationToken deadline, CancellationToken stoppingToken)
    {
        var spec = attempt.Job.Spec;
        var checks = spec.Checks;
        ResponseStatus? code = null;
        string failure;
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

            certificate.Attach(request);
            request.Headers.ConnectionClose = true;
            request.Headers.Add("X-KeepWarm-Run", attempt.Id.Value.ToString());
            using var response = await client.SendAsync(request,
                HttpCompletionOption.ResponseHeadersRead, deadline);
            if (!ResponseStatus.IsValid((int)response.StatusCode))
            {
                return (null, new(RunError.TRANSPORT));
            }
            code = new((int)response.StatusCode);
            return (code, await ResponseInspector.InspectAsync(response, code, checks, _cap, deadline));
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
        return (code, new(failure));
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
