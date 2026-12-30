using KeepWarm.Models;

using Xunit;

namespace KeepWarm.Tests;

public sealed class ResponsePolicyTests
{
    [Theory]
    [InlineData(408)]
    [InlineData(502)]
    [InlineData(503)]
    [InlineData(504)]
    public void OnlyTransientFailuresWithinTheGetBudgetCanRetry(int status)
    {
        var checks = new ResponseChecks(retries: 1);
        var code = new ResponseStatus(status);
        var error = checks.Evaluate(code, false, false);
        Assert.Equal(RunError.HTTP, error!.Value);
        Assert.True(checks.CanRetry(new("GET"), 0, code, error));
        Assert.False(checks.CanRetry(new("POST"), 0, code, error));
        Assert.False(checks.CanRetry(new("GET"), 1, code, error));
        Assert.False(checks.CanRetry(new("GET"), 0, new(500), error));
        Assert.True(checks.CanRetry(new("GET"), 0, null, new(RunError.DNS)));
        Assert.False(checks.CanRetry(new("GET"), 0, code, null));
    }

    [Fact]
    public void ResponseChecksHaveDeterministicPrecedence()
    {
        var checks = new ResponseChecks(expectedCode: 404, slowMs: 200);
        var expected = new ResponseStatus(404);
        Assert.Null(checks.Evaluate(expected, false, true));
        Assert.Equal(RunError.OVERSIZE, checks.Evaluate(new(500), true, false)!.Value);
        Assert.Equal(RunError.HTTP, checks.Evaluate(new(200), false, false)!.Value);
        Assert.Equal(RunError.CONTENT, checks.Evaluate(expected, false, false)!.Value);
        Assert.Null(checks.Complete(expected, null, 200, 0).Error);
        Assert.Equal(RunError.SLOW, checks.Complete(expected, null, 201, 0).Error!.Value);
        Assert.Equal(RunError.TLS, checks.Complete(null, new(RunError.TLS), 201, 0).Error!.Value);
    }
}
