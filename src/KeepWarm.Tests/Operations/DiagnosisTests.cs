using KeepWarm.Models;
using KeepWarm.Routing;

using Xunit;

namespace KeepWarm.Tests;

public sealed class DiagnosisTests
{
    [Fact]
    public void UnclassifiedFailuresDirectTheReaderToRunDetails()
    {
        Assert.Contains("run details", AgentTools.Investigation(null));
        Assert.Contains("host logs", AgentTools.Investigation("unclassified"));
    }

    [Theory]
    [InlineData(RunError.DNS, "dns", "DNS")]
    [InlineData(RunError.CONNECTION, "connection", "reachability")]
    [InlineData(RunError.HTTP, "http", "status")]
    [InlineData(RunError.TIMEOUT, "timeout", "deadlines")]
    [InlineData(RunError.SLOW, "slow", "latency")]
    [InlineData(RunError.CANCELLED, "cancelled", "shutdown")]
    [InlineData(RunError.TLS, "tls", "certificate")]
    [InlineData(RunError.CONTENT, "content", "JSON")]
    [InlineData(RunError.POLICY, "policy", "destination")]
    [InlineData(RunError.OVERSIZE, "response_limit", "size")]
    [InlineData(RunError.TRANSPORT, "transport", "transport")]
    public void StoredCodesRetainTheirMeaning(string constant, string code, string hint)
    {
        Assert.Equal(code, constant);
        Assert.Contains(hint, AgentTools.Investigation(code));
    }
}
