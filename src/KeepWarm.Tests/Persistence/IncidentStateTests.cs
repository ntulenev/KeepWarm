using KeepWarm.Models;
using KeepWarm.Persistence;

using Npgsql;

using Xunit;

namespace KeepWarm.Tests;

public sealed class IncidentStateTests
{
    [Fact]
    public void ExpirySuppressionAndThresholdDetermineTheTransition()
    {
        var job = Probe("Shop");
        var first = Sample(job, 0);
        var state = new IncidentState(job.Id, []);
        var floor = first.Time;
        var threshold = new FailureThreshold(2);
        Assert.Same(state, state.Apply(first, new(1), null, floor, false).State);
        Assert.Same(state, state.Apply(first, new(2), threshold, floor, false).State);
        Assert.Same(state, state.Apply(first, new(1), threshold, floor, true).State);
        Assert.Same(state, state.Apply(first, new(1), threshold, floor.AddTicks(1), false).State);
        var pending = state.Apply(first, new(1), threshold, floor, false);
        Assert.Null(pending.Notification);
        var second = Sample(job, 1) with { InMaintenance = false };
        var opened = pending.State.Apply(second, new(1), threshold, floor, true);
        Assert.Equal(DeliveryKind.Opened, opened.Notification);
        Assert.Equal(second.Id, opened.State.Opening);
        var third = Sample(job, 2);
        var repeated = opened.State.Apply(third, new(1), threshold, floor, false);
        Assert.Null(repeated.Notification);
        Assert.Equal(third.Id, repeated.State.LastFailure);
        Assert.Equal(second.Id, repeated.State.Opening);
        var success = Sample(job, 3, true);
        var closed = repeated.State.Apply(success, new(1), threshold, floor, false);
        Assert.Equal(DeliveryKind.Recovered, closed.Notification);
        Assert.Equal(second.Id, closed.ExistingOpening);
        Assert.Equal(third.Id, closed.LastFailure);
        Assert.Equal(success.Id, closed.Recovery);
        Assert.Empty(closed.State.Failures);
        var expired = repeated.State.Apply(success, new(1), threshold, success.Time, false);
        Assert.Null(expired.Notification);
        Assert.Empty(expired.State.Failures);
        _ = Assert.Throws<ArgumentException>(() => new IncidentState(job.Id, [], true));
        _ = Assert.Throws<ArgumentException>(() =>
            state.Apply(Sample(Probe("Other"), 0), new(1), threshold, floor, false));
    }

    [Fact]
    public void LongStreaksRetainTheLatestHundredFailures()
    {
        var job = Probe("Shop");
        var state = new IncidentState(job.Id, []);
        var threshold = new FailureThreshold(100);
        for (var i = 0; i <= 100; i++)
        {
            var next = state.Apply(Sample(job, i), job.Revision,
                threshold, DateTimeOffset.UnixEpoch, false);
            Assert.Equal(i == 99, next.Notification == DeliveryKind.Opened);
            state = next.State;
        }
        Assert.Equal(100, state.Failures.Length);
        Assert.Equal(_start.AddSeconds(1), state.Failures[^1]);
    }

    [PostgresFact]
    public async Task HostAndDirectImportsProduceIdenticalTransitionsAndLinksAsync()
    {
        await using var pool = await LocalDatabase.CreatePoolAsync();
        var token = CancellationToken.None;
        var storage = new Postgres(pool);
        _ = await storage.LoadAsync(token);
        var job = Probe("Host");
        var legacy = Probe("Import");
        Assert.True(await storage.ImportAsync([job, legacy], AuditActor.System, token));
        await new PortalStore(pool).AlertsAsync(new(true, new(2)), AuditActor.System, token);
        var archive = new Archive(pool);
        Run[] events =
        [
            Sample(job, 0), Sample(job, 1) with { InMaintenance = true },
            Sample(job, 2), Sample(job, 3), Sample(job, 4, true) with { InMaintenance = true },
            Sample(job, 5, true), Sample(job, 6, true), Sample(job, 7), Sample(job, 8)
        ];
        await archive.AppendAsync([events[0], events[0], events[1]], token);
        await archive.AppendAsync(events, token);
        await archive.AppendAsync(events, token);

        var state = new IncidentState(job.Id, []);
        var expected = new List<RunId>();
        foreach (var run in events)
        {
            var next = state.Apply(run, job.Revision, new(2), _start, false);
            if (next.Notification != null)
            {
                expected.Add(run.Id);
            }
            state = next.State;
        }
        Assert.Equal([events[2].Id, events[5].Id, events[8].Id], expected);
        await using var transitions = pool.DataSource.CreateCommand(
            "SELECT event_id FROM keepwarm_notifications ORDER BY sequence");
        await using (var notices = await transitions.ExecuteReaderAsync(token))
        {
            foreach (var id in expected)
            {
                Assert.True(await notices.ReadAsync(token));
                Assert.Equal(id.Value, notices.GetGuid(0));
            }
            Assert.False(await notices.ReadAsync(token));
        }

        await using var copy = pool.DataSource.CreateCommand("""
            INSERT INTO keepwarm_metrics(event_id, job_id, revision, event_time, finished,
                outcome, code, duration_ms, reason, recovery, name, description, method,
                safe_url, timeout_seconds, portal, in_maintenance)
            SELECT gen_random_uuid(), @legacy, revision, event_time, finished, outcome,
                code, duration_ms, reason, recovery, name, description, method,
                safe_url, timeout_seconds, portal, in_maintenance
            FROM keepwarm_metrics WHERE job_id=@host ORDER BY event_time
            """);
        _ = copy.Parameters.AddWithValue("legacy", legacy.Id.Value);
        _ = copy.Parameters.AddWithValue("host", job.Id.Value);
        Assert.Equal(events.Length, await copy.ExecuteNonQueryAsync(token));

        await using var query = pool.DataSource.CreateCommand("""
            SELECT m.job_id, jsonb_agg(jsonb_build_array(n.kind, m.event_time, o.event_time,
                f.event_time, r.event_time, i.opened, i.failures) ORDER BY n.sequence)::text
            FROM keepwarm_notifications n JOIN keepwarm_metrics m USING(event_id)
            JOIN keepwarm_incidents i ON i.job_id=m.job_id
            LEFT JOIN keepwarm_metrics o ON o.event_id=n.opening_id
            LEFT JOIN keepwarm_metrics f ON f.event_id=n.last_failure_id
            LEFT JOIN keepwarm_metrics r ON r.event_id=n.recovery_id
            GROUP BY m.job_id
            """);
        await using var reader = await query.ExecuteReaderAsync(token);
        Assert.True(await reader.ReadAsync(token));
        var trace = reader.GetString(1);
        Assert.Contains("recovered", trace);
        Assert.True(await reader.ReadAsync(token));
        Assert.Equal(trace, reader.GetString(1));
        Assert.False(await reader.ReadAsync(token));
    }

    [PostgresFact]
    public async Task FailedOutboxWriteRollsBackAndConcurrentRetriesOpenOnceAsync()
    {
        await using var pool = await LocalDatabase.CreatePoolAsync();
        var token = CancellationToken.None;
        var storage = new Postgres(pool);
        _ = await storage.LoadAsync(token);
        var job = Probe("Shop");
        Assert.True(await storage.ImportAsync([job], AuditActor.System, token));
        await new PortalStore(pool).AlertsAsync(new(true, new(1)), AuditActor.System, token);
        var archive = new Archive(pool);
        var run = Sample(job, 1);
        await using var fail = pool.DataSource.CreateCommand(
            "ALTER TABLE keepwarm_notifications ADD CONSTRAINT test_failure CHECK (false)");
        _ = await fail.ExecuteNonQueryAsync(token);
        _ = await Assert.ThrowsAsync<PostgresException>(() => archive.AppendAsync([run], token));
        await using var count = pool.DataSource.CreateCommand("""
            SELECT (SELECT count(*) FROM keepwarm_metrics) +
                (SELECT count(*) FROM keepwarm_notifications) +
                (SELECT count(*) FROM keepwarm_incidents)
            """);
        Assert.Equal(0L, await count.ExecuteScalarAsync(token));
        await using var allow = pool.DataSource.CreateCommand(
            "ALTER TABLE keepwarm_notifications DROP CONSTRAINT test_failure");
        _ = await allow.ExecuteNonQueryAsync(token);
        await Task.WhenAll(archive.AppendAsync([run], token), archive.AppendAsync([run], token));
        Assert.Equal(3L, await count.ExecuteScalarAsync(token));
    }

    private static Definition Probe(string name) =>
        new(new(Guid.NewGuid()), new(1), new(new(name), new("Test schedule"),
            new("https://example.test/"), new(60), new(5), false,
            new("GET", null, null), new("Shop")));

    private static Run Sample(Definition job, int offset, bool ok = false)
    {
        var end = _start.AddSeconds(offset);
        return Run.Create(job, new(Guid.NewGuid()), null, end.AddMilliseconds(-1))
            .Complete(end, new(ok ? 200 : 503, ok ? null : "http", 1));
    }

    // Exercise sub-microsecond input that rounds up when stored as timestamptz.
    private static readonly DateTimeOffset _start =
        DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds())
            .AddMinutes(-5).AddTicks(8);
}
