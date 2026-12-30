using System.Text.Json;

using KeepWarm.Models;
using KeepWarm.Transport;

using Xunit;

namespace KeepWarm.Tests;

public sealed class HistoryContractTests
{
    [Fact]
    public void DispatchPreservesValidatedValuesAndDropsTheQuery()
    {
        var spec = new JobSpec(new("Probe"), new("Test"), new("https://example.test/ok?hidden=yes"),
            new(600), new(10), true, new("GET", null, null));
        var job = new Definition(new(Guid.NewGuid()), new(1), spec);
        var now = DateTimeOffset.UnixEpoch;
        var run = Run.Create(job, new(Guid.NewGuid()), now, now) with
        {
            Finish = now,
            Result = new(503, RunError.HTTP, 5)
        };
        Assert.Same(spec.Name, run.Name);
        Assert.Same(spec.Description, run.Description);
        Assert.Same(spec.Timeout, run.Timeout);
        Assert.Same(spec.Payload.Method, run.Method);
        Assert.Equal("https://example.test/ok", run.Url.Value);
        _ = Assert.Throws<ArgumentNullException>(() => run with { Name = null! });
        _ = Assert.Throws<InvalidFieldException>(() => run with { Name = new(new string('x', 100500)) });

        var json = JsonSerializer.SerializeToElement(View.Event(run), JsonSerializerOptions.Web);
        Assert.Equal("Probe", json.GetProperty("name").GetString());
        Assert.Equal(10, json.GetProperty("timeoutSeconds").GetInt32());
        Assert.Equal(503, json.GetProperty("code").GetInt32());
        Assert.Equal("http", json.GetProperty("error").GetString());
        Assert.Equal("failure", json.GetProperty("outcome").GetString());
        Assert.DoesNotContain("hidden", json.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public void HistoryRejectsInvalidOrInterchangedValues()
    {
        _ = Assert.Throws<InvalidFieldException>(() => new RedactedUrl("https://example.test/?secret"));
        _ = Assert.Throws<InvalidFieldException>(() => new RedactedUrl("not a URL"));
        _ = Assert.Throws<InvalidFieldException>(() => new RequestVerb("UNKNOWN"));
        _ = Assert.Throws<InvalidFieldException>(() => new RunOutcome("manual"));
        _ = Assert.Throws<InvalidFieldException>(() => new RunTrigger("success"));
        _ = Assert.Throws<InvalidFieldException>(() => new RunError("busy"));
        _ = Assert.Throws<InvalidFieldException>(() => new SkipReason("http"));
        _ = Assert.Throws<InvalidFieldException>(() => new Result(999, null, 0));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new Result(200, null, -1));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new Result(200, null, 1, -1));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new Result(200, null, 1, 3));
        _ = Assert.Throws<InvalidFieldException>(() => new RecordedChannel("accepted"));
        _ = Assert.Throws<InvalidFieldException>(() => new RecordedOutcome("smtp"));
    }

    [Theory]
    [InlineData("combined", "unknown")]
    [InlineData("outbox", "suppressed")]
    [InlineData("outbox", "pending")]
    [InlineData("webhook", "accepted")]
    public void LegacyAndCurrentRowsShareTheSameWireShape(string channel, string outcome)
    {
        var dto = ChannelResponse.From(new(new(channel), new(outcome), null, null));
        var element = JsonSerializer.SerializeToElement(dto, JsonSerializerOptions.Web);
        Assert.Equal(channel, element.GetProperty("channel").GetString());
        Assert.Equal(outcome, element.GetProperty("outcome").GetString());
        Assert.Equal(["channel", "outcome", "attempted", "completed"],
            element.EnumerateObject().Select(p => p.Name));
    }
}
