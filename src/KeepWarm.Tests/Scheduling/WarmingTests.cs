using KeepWarm.Models;

using Xunit;

namespace KeepWarm.Tests;

public sealed class WarmingTests
{
    [Fact]
    public void SlotsExcludeManualCallsAndMaintenanceInBothRates()
    {
        var empty = new ScheduleTotals(0, 0, 0);
        Assert.Null(empty.ExecutionRate);
        Assert.Null(empty.SuccessRate);
        var missed = new ScheduleTotals(0, 0, 4);
        Assert.Equal(0, missed.ExecutionRate);
        Assert.Equal(0, missed.SuccessRate);
        var mixed = new ScheduleTotals(2, 1, 1);
        Assert.Equal(3, mixed.Eligible);
        Assert.Equal(66.7, mixed.ExecutionRate);
        Assert.Equal(33.3, mixed.SuccessRate);
    }

    [Fact]
    public void WarningsDistinguishCoverageMaintenanceAndSkippedSlots()
    {
        var now = DateTimeOffset.UtcNow;
        var spec = new JobSpec(new("Probe"), new("Test"), new("https://example.test/"),
            new(600), new(10), true, new("GET", null, null), new("Shop"));
        var job = new Job(new(new(Guid.NewGuid()), new(1), spec), now).State;
        var snapshot = new Snapshot(Guid.NewGuid(), now, now, now, now, [job], [], []);
        var success = new ScheduleEvidence(new(Guid.NewGuid()), now, "success", null, now, now, 0);
        WarmingStatus Read(ScheduleEvidence? evidence)
        {
            return WarmingStatus.Inspect(job, snapshot, evidence, true);
        }

        Assert.False(Read(null).Attention);
        Assert.Equal("unknown", Read(null).State);
        Assert.Equal("healthy", Read(success).State);
        var failure = success with { Outcome = "failure", Reason = "http" };
        Assert.Equal("degraded", Read(failure).State);
        Assert.True(Read(failure).Attention);
        Assert.True(Read(failure with { Due = now.AddHours(-2) }).Attention);
        Assert.Equal("gap", Read(failure with { Due = now.AddHours(-2) }).Reason);
        Assert.Equal("history", WarmingStatus.Inspect(job, snapshot, success, false).Reason);
        var skip = failure with { Outcome = "skipped", Reason = "capacity", Missed = 1 };
        Assert.Equal("degraded", Read(skip).State);
        Assert.False(Read(skip).Attention);
        Assert.True(Read(skip with { Missed = 2 }).Attention);
        Assert.Equal("overdue", Read(skip with { Missed = 2 }).State);
        Assert.False(Read(skip with { Reason = "maintenance" }).Attention);
        snapshot = snapshot with { Windows = [new(spec.Portal, now, now.AddMinutes(5))] };
        Assert.Equal("maintenance", Read(failure).State);
        Assert.False(Read(failure).Attention);
        job = job with { Job = job.Job with { Spec = spec with { Enabled = false } } };
        Assert.Equal("paused", Read(failure).State);
        Assert.False(Read(failure).Attention);
    }
}
