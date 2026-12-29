using System.Collections.Immutable;
using System.Text.Json;

using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;

using Microsoft.Extensions.Options;

using Npgsql;

namespace KeepWarm.Persistence;

/// <summary>
/// Stores redacted events and reads bounded reports in PostgreSQL.
/// </summary>
public sealed class Archive : IArchive, IAsyncDisposable
{
    /// <summary>
    /// Creates a separate pool for reporting and cleanup.
    /// </summary>
    /// <param name="options">
    /// Database configuration.
    /// </param>
    public Archive(IOptions<Database> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _pool = NpgsqlDataSource.Create(options.Value.ConnectionString);
    }

    /// <inheritdoc/>
    public async Task<Retention> PolicyAsync(CancellationToken token)
    {
        await using var query = _pool.CreateCommand("SELECT * FROM keepwarm_settings");
        return await ReadPolicyAsync(query, token);
    }

    /// <inheritdoc/>
    public async Task<Retention> ChangeAsync(int days, int expected, DateTimeOffset boundary,
        CancellationToken token)
    {
        await using var query = _pool.CreateCommand("""
            UPDATE keepwarm_settings
            SET metrics_retention_days=@days,
                history_floor=greatest(history_floor, @boundary)
            WHERE metrics_retention_days=@expected RETURNING *
            """);
        _ = query.Parameters.AddWithValue("days", days);
        _ = query.Parameters.AddWithValue("expected", expected);
        _ = query.Parameters.AddWithValue("boundary", boundary);
        return await ReadPolicyAsync(query, token);
    }

    /// <inheritdoc/>
    public async Task<long> CountAsync(DateTimeOffset before, CancellationToken token)
    {
        await using var command = _pool.CreateCommand(
            "SELECT count(*) FROM keepwarm_metrics WHERE event_time < @before");
        _ = command.Parameters.AddWithValue("before", before);
        return (long)(await command.ExecuteScalarAsync(token))!;
    }

    /// <inheritdoc/>
    public async Task AppendAsync(IReadOnlyList<Run> batch, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(batch);
        await using var command = _pool.CreateCommand(INSERT);
        var rows = batch.Select(r => new
        {
            event_id = r.Id.Value,
            job_id = r.JobId.Value,
            revision = r.Revision.Value,
            event_time = r.Time,
            due = r.Due,
            started = r.Start,
            finished = r.Finish,
            outcome = r.Outcome,
            code = r.Result?.Code,
            duration_ms = r.Result?.DurationMs,
            reason = r.Skip ?? r.Result?.Error,
            recovery = r.Recovery,
            name = r.Name,
            description = r.Description,
            method = r.Method,
            safe_url = r.Url,
            timeout_seconds = r.Timeout,
            portal = r.Portal.Value
        });
        _ = command.Parameters.AddWithValue("rows", JsonSerializer.Serialize(rows));
        _ = await command.ExecuteNonQueryAsync(token);
    }

    /// <inheritdoc/>
    public async Task<long> PurgeAsync(DateTimeOffset before, CancellationToken token)
    {
        const int size = 5000;
        await using var expire = _pool.CreateCommand("""
            DELETE FROM keepwarm_changes WHERE changed<@before;
            UPDATE keepwarm_incidents SET failures=ARRAY(
                SELECT ts FROM unnest(failures) ts WHERE ts>=@before)
            WHERE failures[array_length(failures,1)]<@before;
            DELETE FROM keepwarm_incidents WHERE cardinality(failures)=0
            """);
        _ = expire.Parameters.AddWithValue("before", before);
        _ = await expire.ExecuteNonQueryAsync(token);
        long deleted = 0;
        while (true)
        {
            await using var command = _pool.CreateCommand("""
                WITH expired AS (
                    SELECT event_id FROM keepwarm_metrics WHERE event_time < @before
                    ORDER BY event_time, event_id LIMIT @size
                )
                DELETE FROM keepwarm_metrics m USING expired e WHERE m.event_id=e.event_id
                """);
            _ = command.Parameters.AddWithValue("before", before);
            _ = command.Parameters.AddWithValue("size", size);
            var count = await command.ExecuteNonQueryAsync(token);
            deleted += count;
            if (count < size)
            {
                return deleted;
            }

            await Task.Yield();
        }
    }

    /// <inheritdoc/>
    public async Task<ImmutableArray<Run>> PageAsync(HistoryFilter filter, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(filter);
        await using var command = _pool.CreateCommand();
        var where = Conditions(command, filter);
        if (filter.Before.HasValue)
        {
            where += " AND (event_time,event_id) < (@before,@tie)";
            _ = command.Parameters.AddWithValue("before", filter.Before.Value);
            _ = command.Parameters.AddWithValue("tie", filter.Tie!.Value);
        }
        command.CommandText = $"SELECT * FROM keepwarm_metrics WHERE {where} " +
            "ORDER BY event_time DESC, event_id DESC LIMIT @size";
        _ = command.Parameters.AddWithValue("size", HistoryFilter.LIMIT + 1);
        await using var reader = await command.ExecuteReaderAsync(token);
        return await RowsAsync(reader, token);
    }

    /// <inheritdoc/>
    public async Task<Report> MeasureAsync(HistoryFilter filter, DateTimeOffset cutoff,
        IReadOnlyList<JobId> jobs, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(jobs);
        await using var connection = await _pool.OpenConnectionAsync(token);
        await using var transaction = await connection.BeginTransactionAsync(
            System.Data.IsolationLevel.RepeatableRead, token);
        await using var command = connection.CreateCommand();
        var where = Conditions(command, filter);
        command.CommandText = $"""
            SELECT count(*) FILTER (WHERE outcome='success')::int AS ok,
                   count(*) FILTER (WHERE outcome='failure')::int AS failed,
                   count(*) FILTER (WHERE outcome='skipped')::int AS skipped,
                   count(*) FILTER (WHERE outcome='cancelled')::int AS cancelled,
                   count(*) FILTER (WHERE due IS NULL)::int AS manual,
                   count(*) FILTER (WHERE due IS NOT NULL AND outcome<>'skipped')::int AS scheduled,
                   avg(duration_ms) FILTER (WHERE outcome IN ('success','failure'))::float8 AS mean,
                   percentile_disc(0.95) WITHIN GROUP (ORDER BY duration_ms)
                       FILTER (WHERE outcome IN ('success','failure')) AS p95,
                   (SELECT min(event_time) FROM keepwarm_metrics WHERE event_time>=@cutoff) AS oldest
            FROM keepwarm_metrics WHERE {where};
            SELECT date_bin(@step * interval '1 second', event_time, 'epoch'::timestamptz) AS bucket,
                   count(*) FILTER (WHERE outcome='success')::int AS ok,
                   count(*) FILTER (WHERE outcome='failure')::int AS failed,
                   count(*) FILTER (WHERE outcome='skipped')::int AS skipped
            FROM keepwarm_metrics WHERE {where} GROUP BY bucket;
            SELECT m.* FROM unnest(@ids) j(id) CROSS JOIN LATERAL (
                SELECT * FROM keepwarm_metrics WHERE job_id=j.id AND {where}
                ORDER BY event_time DESC, event_id DESC LIMIT 20
            ) m ORDER BY m.event_time DESC, m.event_id DESC;
            SELECT j.id, (SELECT count(*)::int FROM keepwarm_metrics f
                WHERE f.job_id=j.id AND f.outcome='failure' AND f.event_time>=@cutoff
                  AND f.event_time>coalesce((SELECT max(s.event_time) FROM keepwarm_metrics s
                      WHERE s.job_id=j.id AND s.outcome='success' AND s.event_time>=@cutoff),
                      '-infinity'::timestamptz)) AS streak
            FROM unnest(@ids) j(id)
            """;
        var stepSeconds = (int)filter.Period.Step.TotalSeconds;
        _ = command.Parameters.AddWithValue("step", stepSeconds);
        const int reportTimeoutSeconds = 180;
        command.CommandTimeout = Math.Max(command.CommandTimeout, reportTimeoutSeconds);
        _ = command.Parameters.AddWithValue("ids", jobs.Select(j => j.Value).ToArray());
        _ = command.Parameters.AddWithValue("cutoff", cutoff);
        await using var reader = await command.ExecuteReaderAsync(token);
        _ = await reader.ReadAsync(token);
        var ok = (int)reader["ok"];
        var failed = (int)reader["failed"];
        const double percent = 100;
        var totals = new Statistics(ok, failed, (int)reader["skipped"], (int)reader["cancelled"],
            ok + failed == 0 ? null : Math.Round(percent * ok / (ok + failed), 1),
            reader["mean"] is double mean ? Math.Round(mean, 1) : null, reader["p95"] as long?);
        var manual = (int)reader["manual"];
        var scheduled = (int)reader["scheduled"];
        var oldest = Timestamp(reader, "oldest");
        _ = await reader.NextResultAsync(token);
        var buckets = ImmutableArray.CreateBuilder<Bucket>();
        while (await reader.ReadAsync(token))
        {
            buckets.Add(new(Timestamp(reader, "bucket")!.Value.ToUnixTimeSeconds() / stepSeconds, (int)reader["ok"],
                (int)reader["failed"], (int)reader["skipped"]));
        }

        _ = await reader.NextResultAsync(token);
        var marks = await RowsAsync(reader, token);
        _ = await reader.NextResultAsync(token);
        var streaks = ImmutableDictionary.CreateBuilder<JobId, int>();
        while (await reader.ReadAsync(token))
        {
            streaks.Add(new((Guid)reader["id"]), (int)reader["streak"]);
        }

        await reader.CloseAsync();
        await transaction.CommitAsync(token);
        return new(totals, manual, scheduled, oldest, buckets.ToImmutable(), marks, streaks.ToImmutable());
    }

    /// <inheritdoc/>
    public async Task<ImmutableArray<Health>> RestoreAsync(DateTimeOffset cutoff,
        CancellationToken token)
    {
        await using var command = _pool.CreateCommand("""
            SELECT latest.*, s.last_ok, f.last_fail, n.streak FROM keepwarm_jobs j
            CROSS JOIN LATERAL (
                SELECT * FROM keepwarm_metrics WHERE job_id=j.id AND event_time>=@cutoff
                    AND outcome IN ('success','failure')
                ORDER BY event_time DESC,event_id DESC LIMIT 1
            ) latest
            CROSS JOIN LATERAL (
                SELECT max(event_time) AS last_ok FROM keepwarm_metrics
                WHERE job_id=j.id AND outcome='success' AND event_time>=@cutoff
            ) s
            CROSS JOIN LATERAL (
                SELECT max(event_time) AS last_fail FROM keepwarm_metrics
                WHERE job_id=j.id AND outcome='failure' AND event_time>=@cutoff
            ) f
            CROSS JOIN LATERAL (
                SELECT count(*)::int AS streak FROM keepwarm_metrics
                WHERE job_id=j.id AND outcome='failure' AND event_time>=@cutoff
                    AND (s.last_ok IS NULL OR event_time>s.last_ok)
            ) n
            """);
        _ = command.Parameters.AddWithValue("cutoff", cutoff);
        await using var reader = await command.ExecuteReaderAsync(token);
        var rows = ImmutableArray.CreateBuilder<Health>();
        while (await reader.ReadAsync(token))
        {
            var latest = Map(reader);
            rows.Add(new(latest.JobId, latest, Timestamp(reader, "last_ok"),
                Timestamp(reader, "last_fail"), (int)reader["streak"]));
        }
        return rows.ToImmutable();
    }

    /// <inheritdoc/>
    public async Task<ImmutableArray<Maintenance>> WindowsAsync(CancellationToken token)
    {
        await using var query = _pool.CreateCommand("SELECT * FROM keepwarm_maintenance");
        await using var reader = await query.ExecuteReaderAsync(token);
        var windows = ImmutableArray.CreateBuilder<Maintenance>();
        while (await reader.ReadAsync(token))
        {
            windows.Add(new(new((string)reader["portal"]), Timestamp(reader, "starts")!.Value,
                Timestamp(reader, "ends")!.Value));
        }

        return windows.ToImmutable();
    }

    /// <inheritdoc/>
    public async Task WindowAsync(PortalName portal, Maintenance? window, CancellationToken token)
    {
        await using var query = _pool.CreateCommand();
        _ = query.Parameters.AddWithValue("portal", portal.Value);
        query.CommandText = "DELETE FROM keepwarm_maintenance WHERE portal=@portal";
        if (window != null)
        {
            query.CommandText = """
                INSERT INTO keepwarm_maintenance VALUES (@portal,@starts,@ends)
                ON CONFLICT (portal) DO UPDATE SET starts=@starts, ends=@ends
                """;
            _ = query.Parameters.AddWithValue("starts", window.Starts);
            _ = query.Parameters.AddWithValue("ends", window.Ends);
        }
        _ = await query.ExecuteNonQueryAsync(token);
    }

    /// <inheritdoc/>
    public async Task<AlertRule> AlertsAsync(CancellationToken token)
    {
        await using var query = _pool.CreateCommand("""
            SELECT alerts_enabled, failure_threshold,
                (SELECT count(*) FROM keepwarm_notifications WHERE attempted IS NULL) AS pending,
                (SELECT count(*) FROM keepwarm_notifications WHERE attempted IS NOT NULL
                    AND delivered IS DISTINCT FROM true) AS failed
            FROM keepwarm_settings
            """);
        await using var reader = await query.ExecuteReaderAsync(token);
        _ = await reader.ReadAsync(token);
        return new((bool)reader["alerts_enabled"], (int)reader["failure_threshold"],
            (long)reader["pending"], (long)reader["failed"]);
    }

    /// <inheritdoc/>
    public async Task AlertsAsync(bool enabled, int threshold, CancellationToken token)
    {
        await using var query = _pool.CreateCommand("""
            UPDATE keepwarm_settings SET alerts_enabled=@enabled, failure_threshold=@threshold;
            DELETE FROM keepwarm_incidents WHERE NOT @enabled;
            DELETE FROM keepwarm_notifications WHERE NOT @enabled AND attempted IS NULL
            """);
        _ = query.Parameters.AddWithValue("enabled", enabled);
        _ = query.Parameters.AddWithValue("threshold", threshold);
        _ = await query.ExecuteNonQueryAsync(token);
    }

    /// <inheritdoc/>
    public async Task<Notice?> ClaimAsync(CancellationToken token)
    {
        await using var query = _pool.CreateCommand("""
            WITH candidate AS (
                SELECT n.event_id FROM keepwarm_notifications n
                JOIN keepwarm_metrics m USING (event_id) CROSS JOIN keepwarm_settings
                WHERE alerts_enabled AND attempted IS NULL
                    AND event_time>=greatest(history_floor, now()-metrics_retention_days*interval '24 hours')
                    AND NOT EXISTS (SELECT FROM keepwarm_maintenance w WHERE w.portal=m.portal
                        AND starts<=now() AND ends>now())
                ORDER BY sequence LIMIT 1 FOR UPDATE OF n SKIP LOCKED
            )
            UPDATE keepwarm_notifications n SET attempted=now() FROM candidate c, keepwarm_metrics m
            WHERE n.event_id=c.event_id AND c.event_id=m.event_id
            RETURNING n.event_id,n.kind,m.job_id,m.portal,m.event_time
            """);
        await using var reader = await query.ExecuteReaderAsync(token);
        if (!await reader.ReadAsync(token))
        {
            return null;
        }

        return new(new((Guid)reader["event_id"]), new((Guid)reader["job_id"]),
            new((string)reader["portal"]),
            (string)reader["kind"], Timestamp(reader, "event_time")!.Value);
    }

    /// <inheritdoc/>
    public async Task AcknowledgeAsync(RunId id, bool success, CancellationToken token)
    {
        await using var query = _pool.CreateCommand(
            "UPDATE keepwarm_notifications SET delivered=@success WHERE event_id=@id");
        _ = query.Parameters.AddWithValue("id", id.Value);
        _ = query.Parameters.AddWithValue("success", success);
        _ = await query.ExecuteNonQueryAsync(token);
    }

    /// <inheritdoc/>
    public async Task ProbeAsync(CancellationToken token)
    {
        await using var query = _pool.CreateCommand("SELECT singleton FROM keepwarm_settings");
        if (await query.ExecuteScalarAsync(token) is not true)
        {
            throw new InvalidOperationException("History settings unavailable.");
        }
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync() => _pool.DisposeAsync();

    private static async Task<Retention> ReadPolicyAsync(NpgsqlCommand query,
        CancellationToken token)
    {
        await using var reader = await query.ExecuteReaderAsync(token);
        if (!await reader.ReadAsync(token))
        {
            throw new RejectedException("stale");
        }

        return new((int)reader["metrics_retention_days"], Timestamp(reader, "coverage_start")!.Value,
            Timestamp(reader, "history_floor")!.Value);
    }

    private static DateTimeOffset? Timestamp(NpgsqlDataReader reader, string name) =>
        reader[name] is DateTime value ? new DateTimeOffset(value) : null;

    private static async Task<ImmutableArray<Run>> RowsAsync(NpgsqlDataReader reader,
        CancellationToken token)
    {
        var rows = ImmutableArray.CreateBuilder<Run>();
        while (await reader.ReadAsync(token))
        {
            rows.Add(Map(reader));
        }

        return rows.ToImmutable();
    }

    private static Run Map(NpgsqlDataReader row)
    {
        var skipped = (string)row["outcome"] == "skipped";
        var reason = row["reason"] as string;
        return new(new((Guid)row["event_id"]), new((Guid)row["job_id"]),
            new((long)row["revision"]), (string)row["name"], (string)row["description"],
            (string)row["method"], (string)row["safe_url"], (int)row["timeout_seconds"],
            Timestamp(row, "due"), Timestamp(row, "started"), Timestamp(row, "finished"),
            skipped ? null : new(row["code"] as int?, reason, (long)row["duration_ms"]),
            skipped ? reason : null, (bool)row["recovery"], new((string)row["portal"]));
    }

    private static string Conditions(NpgsqlCommand command, HistoryFilter filter)
    {
        var where = "event_time>=@since AND event_time<@until";
        _ = command.Parameters.AddWithValue("since", filter.Period.From);
        _ = command.Parameters.AddWithValue("until", filter.Period.To);
        if (filter.Job is { } job)
        {
            where += " AND job_id=@job";
            _ = command.Parameters.AddWithValue("job", job.Value);
        }
        if (filter.Run is { } run)
        {
            where += " AND event_id=@run";
            _ = command.Parameters.AddWithValue("run", run.Value);
        }
        if (filter.Portal is { } portal)
        {
            where += " AND portal=@portal";
            _ = command.Parameters.AddWithValue("portal", portal.Value);
        }
        if (filter.Outcome != null)
        {
            where += " AND outcome=@outcome";
            _ = command.Parameters.AddWithValue("outcome", filter.Outcome);
        }
        if (filter.Code != null)
        {
            where += " AND code=@code";
            _ = command.Parameters.AddWithValue("code", filter.Code.Value);
        }
        return where + (filter.Trigger switch
        {
            null => "",
            "manual" => " AND due IS NULL",
            "scheduled" => " AND due IS NOT NULL",
            _ => throw new InvalidFieldException("trigger", "Use manual or scheduled.")
        });
    }

    private const string INSERT = """
        INSERT INTO keepwarm_metrics
        SELECT * FROM jsonb_populate_recordset(NULL::keepwarm_metrics, CAST(@rows AS jsonb))
        ON CONFLICT (event_id) DO NOTHING
        """;
    private readonly NpgsqlDataSource _pool;
}
