using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;
using KeepWarm.Transport;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

using Xunit;

namespace KeepWarm.Tests;

public sealed class MonitoringTests
{
    [Theory]
    [InlineData("\"none\"", "none", true)]
    [InlineData("true", "true", true)]
    [InlineData("false", "false", true)]
    [InlineData("0", "0", true)]
    [InlineData("null", "null", true)]
    [InlineData("true", "false", false)]
    [InlineData("{}", "{}", false)]
    [InlineData("[]", "[]", false)]
    public async Task EvaluatesStatusFieldsAsync(string json, string value, bool matches)
    {
        var body = "{\"status\":{\"indicator\":" + json + "}}";
        await using var target = await Fixture.StartAsync(ctx => ctx.Response.WriteAsync(body));
        using var host = new Portal();
        using var scope = host.Services.CreateScope();
        var executor = scope.ServiceProvider.GetRequiredService<IExecutor>();
        var checks = new ResponseChecks(200, jsonPath: "status.indicator", jsonValue: value);
        var job = new Definition(new(Guid.NewGuid()), new(1),
            new(new("Fixture"), new("Test"), new(target.Url), new(600), new(10), false,
                new("GET", null, null), default, checks));
        var result = await executor.SendAsync(new(new(Guid.NewGuid()), job, null, DateTimeOffset.UtcNow),
            CancellationToken.None);
        Assert.Equal(matches ? null : "content", result.Error?.Value);
    }

    [Fact]
    public async Task OnlyTransientGetsRetryAndChecksClassifyFailuresAsync()
    {
        var requests = 0;
        await using var target = await Fixture.StartAsync(async ctx =>
        {
            var n = Interlocked.Increment(ref requests);
            if (n == 1)
            {
                ctx.Response.StatusCode = 503;
                return;
            }

            if (n == 5)
            {
                await Task.Delay(50);
            }

            ctx.Response.StatusCode = 201;
            await ctx.Response.WriteAsync(/*lang=json,strict*/ """{"worker":{"status":"ready"}}""");
        });
        using var host = new Portal();
        using var scope = host.Services.CreateScope();
        var executor = scope.ServiceProvider.GetRequiredService<IExecutor>();
        Task<Result> InvokeAsync(ResponseChecks checks)
        {
            var job = new Definition(new(Guid.NewGuid()), new(1),
                new(new("Fixture"), new("Test"), new(target.Url), new(600), new(5), true,
                    new("GET", null, null), default, checks));
            return executor.SendAsync(new(new(Guid.NewGuid()), job, null, DateTimeOffset.UtcNow),
                CancellationToken.None);
        }

        var ok = await InvokeAsync(new(201, "ready", "worker.status", "ready", retries: 1));
        Assert.Null(ok.Error?.Value);
        Assert.Equal(1, ok.Retries);
        Assert.Equal("content", (await InvokeAsync(new(201, "missing", retries: 2))).Error?.Value);
        Assert.Equal("http", (await InvokeAsync(new(200, retries: 1))).Error?.Value);
        Assert.Equal("slow", (await InvokeAsync(new(slowMs: 1))).Error?.Value);
        Assert.Equal(5, requests);
    }

    [Fact]
    public void InvalidChecksAndWriteRetriesAreRejected()
    {
        _ = Assert.Throws<InvalidFieldException>(() => new ResponseChecks(99));
        _ = Assert.Throws<InvalidFieldException>(() => new ResponseChecks(retries: 3));
        _ = Assert.Throws<InvalidFieldException>(() => new ResponseChecks(jsonPath: "worker.status"));
        _ = Assert.Throws<InvalidFieldException>(() => new Draft("Write", "Test", "https://example.test/",
            "POST", 600, 5, false, null, null, Retries: 1).Parse());
    }

    [Fact]
    public void CsvEscapesSpreadsheetInstructionsAndOmitsSensitiveData()
    {
        var draft = new Draft("=1+1", "private purpose", "https://example.test/?secret=hidden",
            "GET", 600, 5, false, null, null, "Shop, Europe");
        var job = new Definition(new(Guid.NewGuid()), new(1), draft.Parse());
        var row = Csv.Row(Run.Create(job, new(Guid.NewGuid()), DateTimeOffset.UtcNow, null, "busy"));
        Assert.Contains("\"'=1+1\"", row);
        Assert.Contains("\"Shop, Europe\"", row);
        Assert.DoesNotContain("private", row);
        Assert.DoesNotContain("hidden", row);
    }
}
