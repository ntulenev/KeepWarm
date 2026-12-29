using System.Net.Sockets;

using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;

using Microsoft.Extensions.Options;

namespace KeepWarm.Outbound;

/// <summary>
/// Executes one request with a single deadline and no application retries.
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
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        cts.CancelAfter(TimeSpan.FromSeconds(spec.Timeout.Seconds));
        var deadline = cts.Token;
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
            var buffer = new byte[chunk];
            long total = 0;
            while (await body.ReadAsync(buffer, deadline) is var read && read > 0)
            {
                total += read;
                if (total <= _cap)
                {
                    continue;
                }

                failure = "response_limit";
                break;
            }
            if (!response.IsSuccessStatusCode)
            {
                failure ??= "http";
            }
        }
        catch (OperationCanceledException)
        {
            failure = token.IsCancellationRequested ? "cancelled" : "timeout";
        }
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
        return new(code, failure, (long)_clock.GetElapsedTime(start).TotalMilliseconds);
    }

    /// <summary>
    /// Named client restricted to managed scheduler traffic.
    /// </summary>
    internal const string CLIENT = "scheduler";
    private readonly IHttpClientFactory _clients;
    private readonly TimeProvider _clock;
    private readonly int _cap;
}
