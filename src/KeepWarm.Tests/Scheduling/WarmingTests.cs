using System.Text.Json;

using KeepWarm.Models;
using KeepWarm.Transport;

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
    public void ReaderProjectionOmitsRequestDataAndKeepsEvidenceOutsideTheRange()
    {
        var now = DateTimeOffset.UtcNow;
        var spec = new JobSpec(new("Probe"), new("Test"), new("https://example.test/?q=private"),
            new(600), new(10), true, new("POST", "private", "text/plain"), new("Shop"));
        var job = new Job(new(new(Guid.NewGuid()), new(1), spec), now).State;
        var snapshot = new Snapshot(new(Guid.NewGuid()), now, now, now, now, [job], [], []);
        var filter = new RunQuery(null, null, now.AddDays(-1), null, null, null, null).Filter(now);
        var evidence = new ScheduleEvidence(new(Guid.NewGuid()), now, new("skipped"), new("busy"),
            now.AddHours(-2), now.AddHours(-3), 2);
        var activity = new JobActivity([]);
        activity = activity with { Schedules = activity.Schedules.Add(job.Job.Id, evidence) };
        var policy = new Retention(new(7), now.AddDays(-3), DateTimeOffset.UnixEpoch);
        var status = new HistoryStatus(policy, 0, HistoryLoss.Empty, false, now, 0, false, 0);
        JsonElement Project(HistoryStatus writer)
        {
            return JsonSerializer.SerializeToElement(View.Warming(snapshot, filter, activity, writer,
                new(0, 0, 0)), JsonSerializerOptions.Web);
        }

        var payload = View.Warming(snapshot, filter, activity, status, new(0, 0, 0));
        _ = Assert.IsType<CoverageResponse>(payload.GetType().GetProperty("completeness")!.GetValue(payload));
        var projection = Project(status);
        Assert.Equal(["start", "limited", "pending", "missing", "delayed", "partial", "monitoring"],
            projection.GetProperty("completeness").EnumerateObject().Select(p => p.Name));
        Assert.DoesNotContain("private", projection.GetRawText());
        Assert.DoesNotContain("example.test", projection.GetRawText());
        Assert.False(projection.GetProperty("partial").GetBoolean());
        var interrupted = Project(status with
        {
            Monitoring = new(now.AddDays(-2), now, false, [new(filter.Period.From, filter.Period.To, GapCause.Heartbeat)])
        });
        Assert.True(interrupted.GetProperty("partial").GetBoolean());
        var coverage = interrupted.GetProperty("completeness").GetProperty("monitoring");
        Assert.Equal(["from", "to", "percentage", "gaps"], coverage.EnumerateObject().Select(p => p.Name));
        var gap = Assert.Single(coverage.GetProperty("gaps").EnumerateArray());
        Assert.Equal(["from", "to", "estimated", "cause", "affected"], gap.EnumerateObject().Select(p => p.Name));
        Assert.DoesNotContain("private", interrupted.GetRawText());
        var row = Assert.Single(projection.GetProperty("jobs").EnumerateArray());
        Assert.Equal("overdue", row.GetProperty("state").GetString());
        Assert.Equal("busy", row.GetProperty("reason").GetString());
        Assert.Equal(evidence.Attempt, row.GetProperty("lastAttempt").GetDateTimeOffset());
        Assert.Equal(evidence.Success, row.GetProperty("lastSuccess").GetDateTimeOffset());
        Assert.Equal(1, projection.GetProperty("portals")[0].GetProperty("attention").GetInt32());
        Assert.True(Project(status with { Pending = 1 }).GetProperty("partial").GetBoolean());
        Assert.True(Project(status with { WriteFailed = true }).GetProperty("partial").GetBoolean());
        Assert.True(Project(status with { Policy = new(new(1), policy.Coverage, policy.Floor) }).GetProperty("partial").GetBoolean());
    }

    [Fact]
    public void WarningsDistinguishCoverageMaintenanceAndSkippedSlots()
    {
        var now = DateTimeOffset.UtcNow;
        var spec = new JobSpec(new("Probe"), new("Test"), new("https://example.test/"),
            new(600), new(10), true, new("GET", null, null), new("Shop"));
        var job = new Job(new(new(Guid.NewGuid()), new(1), spec), now).State;
        var snapshot = new Snapshot(new(Guid.NewGuid()), now, now, now, now, [job], [], []);
        var success = new ScheduleEvidence(new(Guid.NewGuid()), now, new("success"), null, now, now, 0);
        WarmingStatus Read(ScheduleEvidence? evidence)
        {
            return WarmingStatus.Inspect(job, snapshot, evidence, true);
        }

        Assert.False(Read(null).Attention);
        Assert.Equal("unknown", Read(null).State.Value);
        Assert.Equal("healthy", Read(success).State.Value);
        var failure = success with { Outcome = new("failure"), Reason = new("http") };
        Assert.Equal("degraded", Read(failure).State.Value);
        Assert.True(Read(failure).Attention);
        Assert.True(Read(failure with { Due = now.AddHours(-2) }).Attention);
        Assert.Equal("gap", Read(failure with { Due = now.AddHours(-2) }).Reason?.Value);
        Assert.Equal("history", WarmingStatus.Inspect(job, snapshot, success, false).Reason?.Value);
        var cancelled = success with { Outcome = new(RunOutcome.CANCELLED), Success = null };
        Assert.Equal(RunOutcome.CANCELLED, Read(cancelled).Reason?.Value);
        Assert.True(Read(cancelled).Attention);
        snapshot = snapshot with { Windows = [new(new("Other"), now, now.AddMinutes(5))] };
        Assert.Equal("healthy", Read(success).State.Value);
        var skip = failure with { Outcome = new("skipped"), Reason = new("capacity"), Missed = 1 };
        Assert.Equal("degraded", Read(skip).State.Value);
        Assert.False(Read(skip).Attention);
        Assert.True(Read(skip with { AttemptOutcome = new("failure") }).Attention);
        Assert.True(Read(skip with { AttemptOutcome = new("cancelled") }).Attention);
        Assert.False(Read(skip with { AttemptOutcome = new("success") }).Attention);
        Assert.True(Read(skip with { Missed = 2 }).Attention);
        Assert.Equal("overdue", Read(skip with { Missed = 2 }).State.Value);
        Assert.False(Read(skip with { Reason = new("maintenance") }).Attention);
        var changed = job with
        {
            Job = job.Job with { Revision = new(2), CadenceSince = new(2), FirstExpected = now.AddSeconds(-20) }
        };
        Assert.Equal("gap", WarmingStatus.Inspect(changed, snapshot, null, true).Reason?.Value);
        Assert.Equal("gap", WarmingStatus.Inspect(changed, snapshot, success, true).Reason?.Value);
        snapshot = snapshot with { Windows = [new(spec.Portal, now, now.AddMinutes(5))] };
        Assert.Equal("maintenance", Read(failure).State.Value);
        Assert.False(Read(failure).Attention);
        job = job with { Job = job.Job with { Spec = spec with { Enabled = false } } };
        Assert.Equal("paused", Read(failure).State.Value);
        Assert.False(Read(failure).Attention);
    }
}
