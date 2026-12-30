using System.Net;
using System.Net.Sockets;

using KeepWarm.Models;
using KeepWarm.Outbound;

using Microsoft.Extensions.Options;

using Xunit;

namespace KeepWarm.Tests;

public sealed class ExecutorTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task RetryReportsOnlyItsOwnHeadersAsync(bool headers, bool cancel)
    {
        using var stop = new CancellationTokenSource();
        var calls = 0;
        using var transport = new StubTransport((_, _) =>
        {
            if (++calls == 1)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            }

            if (cancel)
            {
                stop.Cancel();
            }

            if (!headers)
            {
                throw new OperationCanceledException();
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StreamContent(new InterruptedBody())
            });
        });
        var result = await ExecuteAsync(transport, new(retries: 1), token: stop.Token);
        Assert.Equal(1, result.Retries);
        Assert.Equal(cancel ? RunError.CANCELLED : RunError.TIMEOUT, result.Error!.Value);
        Assert.Equal(headers ? 200 : null, result.Code?.Value);
    }

    [Theory]
    [InlineData(HttpRequestError.NameResolutionError, RunError.DNS, 1)]
    [InlineData(HttpRequestError.ConnectionError, RunError.CONNECTION, 1)]
    [InlineData(HttpRequestError.SecureConnectionError, RunError.TLS, 0)]
    [InlineData(HttpRequestError.InvalidResponse, RunError.TRANSPORT, 0)]
    public async Task OnlyTransientTransportErrorsRetryAsync(HttpRequestError error, string expected, int retries)
    {
        var calls = 0;
        using var transport = new StubTransport((_, _) =>
        {
            calls++;
            throw new HttpRequestException(error);
        });
        var result = await ExecuteAsync(transport, new ResponseChecks(retries: 1));
        Assert.Equal(expected, result.Error?.Value);
        Assert.Null(result.Code);
        Assert.Equal(retries, result.Retries);
        Assert.Equal(1 + retries, calls);
    }

    [Fact]
    public async Task PreservesTheUnderlyingFailureAndCancellationReasonAsync()
    {
        async Task<string?> FailureAsync(Exception error, CancellationToken token = default)
        {
            using var transport = new StubTransport((_, _) => throw error);
            return (await ExecuteAsync(transport, new ResponseChecks(), token: token)).Error?.Value;
        }

        Assert.Equal(RunError.POLICY, await FailureAsync(new HttpRequestException("", new PolicyException())));
        foreach (var socket in new[] { SocketError.HostNotFound, SocketError.TryAgain, SocketError.NoData })
        {
            var inner = new SocketException((int)socket);
            Assert.Equal(RunError.DNS, await FailureAsync(new HttpRequestException("", inner)));
        }

        Assert.Equal(RunError.TRANSPORT, await FailureAsync(new IOException()));
        Assert.Equal(RunError.TIMEOUT, await FailureAsync(new OperationCanceledException()));
        Assert.Equal(RunError.CANCELLED, await FailureAsync(new OperationCanceledException(), new CancellationToken(true)));
    }

    [Theory]
    [InlineData("{", RunError.CONTENT)]
    [InlineData("{}", RunError.CONTENT)]
    [InlineData(/*lang=json,strict*/ "{\"probe\":null}", RunError.CONTENT)]
    [InlineData(/*lang=json,strict*/ "{\"probe\":[]}", RunError.CONTENT)]
    [InlineData(/*lang=json,strict*/ "{\"probe\":{\"status\":\"ok\"}}", null)]
    public async Task IncompleteJsonIsAContentFailureAsync(string body, string? error)
    {
        using var transport = Respond(body);
        var result = await ExecuteAsync(transport, new ResponseChecks(jsonPath: "probe.status", jsonValue: "ok"));
        Assert.Equal(200, result.Code?.Value);
        Assert.Equal(error, result.Error?.Value);
    }

    [Fact]
    public async Task TextOnlyChecksRespectLineEndingsAsync()
    {
        using var transport = Respond("one\r\ntwo");
        Assert.Null((await ExecuteAsync(transport, new ResponseChecks(contains: "one\r\ntwo"))).Error?.Value);
        Assert.Equal(RunError.CONTENT, (await ExecuteAsync(transport, new ResponseChecks(contains: "one\ntwo"))).Error?.Value);
    }

    [Fact]
    public async Task ScheduledDeadlineCanBeTriggeredWithoutWaitingAsync()
    {
        var clock = new DeadlineClock();
        using var transport = new StubTransport(async (_, token) =>
        {
            clock.Expire!.Invoke();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var result = await ExecuteAsync(transport, new ResponseChecks(), clock, stop.Token);
        Assert.Equal(TimeSpan.FromSeconds(10), clock.Due);
        Assert.Equal(RunError.TIMEOUT, result.Error?.Value);
    }

    private static StubTransport Respond(string body) => new((_, _) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) }));

    private static Task<Result> ExecuteAsync(StubTransport transport, ResponseChecks checks,
        TimeProvider? clock = null, CancellationToken token = default)
    {
        var executor = new Executor(transport, Options.Create(new Limits()), clock ?? TimeProvider.System);
        var job = new Definition(new(Guid.NewGuid()), new(1),
            new(new("Fixture"), new("Test"), new("https://example.test/"), new(600), new(10), false,
                new("GET", null, null), default, checks));
        return executor.SendAsync(new(new(Guid.NewGuid()), job, null, DateTimeOffset.UtcNow), token);
    }
}
