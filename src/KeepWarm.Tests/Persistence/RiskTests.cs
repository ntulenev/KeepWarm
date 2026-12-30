using KeepWarm.Models;
using KeepWarm.Persistence;

using Xunit;

namespace KeepWarm.Tests;

public sealed class RiskTests
{
    [Theory]
    [InlineData(1, 1, 3)]
    [InlineData(366, 7, 3)]
    [InlineData(30, 30, 3)]
    [InlineData(30, 0, 3)]
    [InlineData(30, 7, 1)]
    [InlineData(30, 7, 11)]
    public void InvalidThresholdsAreRejected(int warning, int critical, int checks) =>
        _ = Assert.Throws<InvalidFieldException>(() => new RiskPolicy(new(1), warning, critical, checks));

    [Fact]
    public void WarningsUseExactExpiryAndRequireAnObservation()
    {
        var now = DateTimeOffset.UtcNow;
        var evidence = new RiskEvidence(new(1), _policy, now, now.AddDays(30), []);
        Assert.True(evidence.CertificateAt(now)!.Warning);
        Assert.False(evidence.CertificateAt(now.AddTicks(-1))!.Warning);
        Assert.False(evidence.CertificateAt(now)!.Critical);
        Assert.True(evidence.CertificateAt(now.AddDays(23))!.Critical);
        Assert.Equal(1, evidence.CertificateAt(now.AddDays(29).AddHours(23))!.Days);
        Assert.True(evidence.CertificateAt(now.AddDays(30))!.Expired);
        Assert.Null(new RiskEvidence(new(1), _policy, null, null, []).CertificateAt(now));
        _ = Assert.Throws<ArgumentException>(() => new RiskEvidence(new(1), _policy, now, null, []));
    }

    [Fact]
    public void LatencyRequiresEnoughComparableHistoryAndConsecutiveChecks()
    {
        Assert.Null(LatencyTrend.Assess([2000, 50, 50, 50, 50], _policy).BaselineMs);
        var spike = LatencyTrend.Assess([1200, 110, 125, 100, 100, 100, 100, 2000], _policy);
        Assert.Equal(100, spike.BaselineMs);
        Assert.True(spike.PossibleColdStart);
        Assert.False(spike.Degraded);
        var broken = LatencyTrend.Assess([1500, null, 600, 100, 100, 100, 100, 100], _policy);
        Assert.False(broken.PossibleColdStart);
        Assert.False(broken.Degraded);
        Assert.Equal(1, broken.SlowCount);
        var trend = LatencyTrend.Assess([1500, 351, 351, 90, 100, 100, 102, 120, 130], _policy);
        Assert.Equal(101, trend.BaselineMs);
        Assert.True(trend.Degraded);
        Assert.False(trend.PossibleColdStart);
        Assert.Equal(3, trend.SlowCount);
        Assert.False(LatencyTrend.Assess([349, 349, 349, 100, 100, 100, 100, 100], _policy).Degraded);
        Assert.False(LatencyTrend.Assess([999, 999, 999, 500, 500, 500, 500, 500], _policy).Degraded);
        _ = Assert.Throws<ArgumentException>(() => LatencyTrend.Assess([-1], _policy));
    }

    [PostgresFact]
    public async Task CurrentRiskIgnoresChartFiltersAndUsesOnlyRetainedComparableEvidenceAsync()
    {
        await using var pool = await LocalDatabase.CreatePoolAsync();
        var storage = new Postgres(pool);
        var token = CancellationToken.None;
        _ = await storage.LoadAsync(token);
        var settings = new PortalStore(pool);
        Assert.Equal(_policy, await settings.RisksAsync(token));
        var configured = new RiskPolicy(new(2), 20, 4, 2);
        await settings.SaveRisksAsync(configured, AuditActor.System, token);
        _ = await Assert.ThrowsAsync<RejectedException>(() =>
            settings.SaveRisksAsync(configured, AuditActor.System, token));
        var now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        var job = Definition.Schedule(null, new(new("Test"), new("Test"), new("https://example.test/"),
            new(600), new(10), true, new("GET", null, null), new("Shop")), now.AddDays(-1), [], 0);
        Assert.True(await storage.CommitAsync(null, job, AuditActor.System, new("create"), token));
        var archive = new Archive(pool);
        var cutoff = now.AddDays(-1);
        var expires = now.AddDays(10);
        Run Metric(int minutes, bool manual, Result result)
        {
            var time = now.AddMinutes(-minutes);
            return Run.Create(job, new(Guid.NewGuid()), manual ? null : time, time).Complete(time, result);
        }

        await archive.AppendAsync([.. Enumerable.Range(1, 9)
            .Select(i => Metric(i * 60, false, new(200, null, i <= 2 ? 750 : 100))),
            Metric(30, true, new(200, null, 1) { CertificateExpires = expires })], token);
        _ = await storage.LoadAsync(token);
        Assert.Equal(configured, await settings.RisksAsync(token));
        var filter = new HistoryFilter(Period.Select("1h", now), job.Id, null, null, null, null, null, null);
        var report = await archive.MeasureAsync(filter, cutoff, [job.Id], token);
        var risk = report.Activity.Risks[job.Id];
        Assert.Equal(expires, risk.Expires);
        Assert.Equal(now.AddMinutes(-30), risk.Observed);
        Assert.True(risk.Latency.Degraded);
        Assert.Equal(750, risk.Latency.LatestMs);
        Assert.Equal(100, risk.Latency.BaselineMs);
        var idle = new HistoryFilter(Period.Select("1h", now.AddHours(3)), job.Id, null, null, null, null, null, null);
        var noMarks = await archive.ActivityAsync(idle, [job.Id], token, cutoff);
        Assert.Empty(noMarks.Marks);
        Assert.Equal(risk, noMarks.Risks[job.Id]);
        Assert.Equal(expires, (await archive.PageAsync(filter, token))[0].Result!.CertificateExpires);
        await archive.AppendAsync([Metric(20, false, new(200, null, 5000, 1)),
            Metric(10, false, new(200, null, 4000)) with { InMaintenance = true }], token);
        var next = (await archive.ActivityAsync(filter, [job.Id], token, cutoff)).Risks[job.Id];
        Assert.Null(next.Latency.LatestMs);
        Assert.False(next.Latency.Degraded);
        var recent = (await archive.ActivityAsync(filter, [job.Id], token, now.AddMinutes(-25))).Risks[job.Id];
        Assert.Null(recent.Expires);
        Assert.Null(recent.Latency.BaselineMs);
        var edited = Definition.Schedule(new Job(job, now).State, job.Spec with
        {
            Target = new("https://other.example.test/")
        }, now, [], 0);
        Assert.True(await storage.CommitAsync(job, edited, AuditActor.System, new("edit"), token));
        var reset = (await archive.ActivityAsync(filter, [job.Id], token, cutoff)).Risks[job.Id];
        Assert.Null(reset.Latency.BaselineMs);
        Assert.Null(reset.Expires);
    }

    private static readonly RiskPolicy _policy = new(new(1), 30, 7, 3);
}
