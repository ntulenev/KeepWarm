using System.Collections.Immutable;
using System.Text.Json;

using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;

using Npgsql;

namespace KeepWarm.Persistence;

/// <summary>
/// Stores redacted events and reads bounded reports in PostgreSQL.
/// </summary>
public sealed class Archive : IArchive
{
    /// <summary>
    /// Uses the connection pool owned by the host.
    /// </summary>
    /// <param name="pool">
    /// Shared, validated PostgreSQL data source.
    /// </param>
    public Archive(IDatabasePool pool)
    {
        ArgumentNullException.ThrowIfNull(pool);
        _pool = pool.DataSource;
    }

    /// <inheritdoc/>
    public async Task<Retention> PolicyAsync(CancellationToken token)
    {
        await using var query = _pool.CreateCommand("SELECT * FROM keepwarm_settings");
        return await ReadPolicyAsync(query, token);
    }

    /// <inheritdoc/>
    public async Task<HistoryLoss> LossAsync(DateTimeOffset cutoff, CancellationToken token)
    {
        await using var query = _pool.CreateCommand("""
            SELECT dropped_total,writer_recovering,first_event,last_event
            FROM keepwarm_settings LEFT JOIN keepwarm_history_gaps ON last_event>=@cutoff
            ORDER BY position
            """);
        _ = query.Parameters.AddWithValue("cutoff", cutoff);
        await using var reader = await query.ExecuteReaderAsync(token);
        _ = await reader.ReadAsync(token);
        var count = (long)reader["dropped_total"];
        var recovering = (bool)reader["writer_recovering"];
        var gaps = ImmutableArray.CreateBuilder<HistoryGap>();
        do
        {
            if (Timestamp(reader, "first_event") is { } first)
            {
                gaps.Add(new(first, Timestamp(reader, "last_event")!.Value));
            }
        } while (await reader.ReadAsync(token));

        return new(count, recovering, gaps.ToImmutable());
    }

    /// <inheritdoc/>
    public async Task SaveLossAsync(HistoryLoss loss, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(loss);
        // A single Npgsql batch runs in one implicit transaction.
        await using var query = _pool.CreateCommand("""
            UPDATE keepwarm_settings SET dropped_total=@count,writer_recovering=@recovering;
            DELETE FROM keepwarm_history_gaps;
            INSERT INTO keepwarm_history_gaps(position,first_event,last_event)
            SELECT n,a,b FROM unnest(@first,@last) WITH ORDINALITY AS gap(a,b,n)
            """);
        _ = query.Parameters.AddWithValue("count", loss.Count);
        _ = query.Parameters.AddWithValue("recovering", loss.Recovering);
        _ = query.Parameters.AddWithValue("first", loss.Gaps.Select(g => g.First.UtcDateTime).ToArray());
        _ = query.Parameters.AddWithValue("last", loss.Gaps.Select(g => g.Last.UtcDateTime).ToArray());
        _ = await query.ExecuteNonQueryAsync(token);
    }

    /// <inheritdoc/>
    public async Task<Retention> ChangeAsync(RetentionDays days, RetentionDays expected, DateTimeOffset boundary,
        AuditActor actor, CancellationToken token)
    {
        await using var query = _pool.CreateCommand("""
            WITH changed AS (
            UPDATE keepwarm_settings
            SET metrics_retention_days=@days,
                history_floor=greatest(history_floor, @boundary)
            WHERE metrics_retention_days=@expected RETURNING *
            ), audit AS (
                INSERT INTO keepwarm_changes(actor,action,detail)
                SELECT @actor,'retention',concat(@expected,' to ',@days,' days') FROM changed
            )
            SELECT * FROM changed
            """);
        ArgumentNullException.ThrowIfNull(days);
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(actor);
        _ = query.Parameters.AddWithValue("actor", actor.Value);
        _ = query.Parameters.AddWithValue("days", days.Value);
        _ = query.Parameters.AddWithValue("expected", expected.Value);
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
        if (batch.Count == 0)
        {
            return;
        }
        var events = batch.DistinctBy(r => r.Id).ToArray();
        var rows = events.Select(r => new
        {
            event_id = r.Id.Value,
            job_id = r.JobId.Value,
            revision = r.Revision.Value,
            event_time = r.Time,
            due = r.Due,
            started = r.Start,
            finished = r.Finish,
            outcome = r.Outcome.Value,
            code = r.Result?.Code?.Value,
            duration_ms = r.Result?.DurationMs,
            certificate_expires = r.Result?.CertificateExpires,
            retries = r.Result?.Retries ?? 0,
            reason = r.Skip?.Value ?? r.Result?.Error?.Value,
            recovery = r.Recovery,
            in_maintenance = r.InMaintenance,
            name = r.Name.Value,
            description = r.Description.Value,
            method = r.Method.Value,
            safe_url = r.Url.Value,
            timeout_seconds = r.Timeout.Seconds,
            portal = r.Portal.Value
        });
        await using var connection = await _pool.OpenConnectionAsync(token);
        await using var transaction = await connection.BeginTransactionAsync(token);
        await using var command = connection.CreateCommand();
        command.CommandText = INSERT;
        _ = command.Parameters.AddWithValue("rows", JsonSerializer.Serialize(rows));
        _ = command.Parameters.AddWithValue("jobs", events.Select(r => r.JobId.Value).Distinct().ToArray());
        await using var writes = connection.CreateBatch();
        await using (var reader = await command.ExecuteReaderAsync(token))
        {
            await IncidentWriter.PrepareAsync(events, reader, writes, token);
        }
        if (writes.BatchCommands.Count != 0)
        {
            _ = await writes.ExecuteNonQueryAsync(token);
        }
        await transaction.CommitAsync(token);
    }

    /// <inheritdoc/>
    public async Task<long> PurgeAsync(DateTimeOffset before, CancellationToken token)
    {
        const int size = 5000;
        await using var expire = _pool.CreateCommand("""
            DELETE FROM keepwarm_changes WHERE changed<@before;
            DELETE FROM keepwarm_history_gaps WHERE last_event<@before;
            DELETE FROM keepwarm_interruptions WHERE resumed<=@before;
            DELETE FROM keepwarm_receipts WHERE event_time<@before;
            DELETE FROM keepwarm_missed_batches WHERE event_time<@before;
            DELETE FROM keepwarm_tls_events WHERE event_time<@before;
            DELETE FROM keepwarm_tls_claims WHERE expires<@before;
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
        command.CommandText = PageSql(command, filter);
        await using var reader = await command.ExecuteReaderAsync(token);
        return await RowsAsync(reader, token);
    }

    /// <inheritdoc/>
    public async Task<HistoryPage> BrowseAsync(HistoryFilter filter, DateTimeOffset cutoff, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(filter);
        await using var command = _pool.CreateCommand();
        var page = PageSql(command, filter);
        var scope = filter.Portal == null ? "" : "WHERE portal=@portal";
        _ = command.Parameters.AddWithValue("cutoff", cutoff);
        command.CommandText = $"""
            WITH grouped AS (
                SELECT job_id, portal, max(event_time) AS latest, {TRIGGERS}
                FROM keepwarm_metrics WHERE event_time>=@since AND event_time<@until
                GROUP BY job_id, portal
            )
            SELECT counts.*, page.*,
                CASE WHEN row_number() OVER (ORDER BY page.event_time DESC, page.event_id DESC) = 1
                     THEN ({CHOICES}) END AS choices
            FROM (
                SELECT coalesce(sum(manual),0)::int AS manual,
                    coalesce(sum(scheduled),0)::int AS scheduled, {OLDEST}
                FROM grouped {scope}
            ) counts LEFT JOIN ({page}) page ON true
            ORDER BY page.event_time DESC, page.event_id DESC
            """;
        await using var reader = await command.ExecuteReaderAsync(token);
        _ = await reader.ReadAsync(token);
        var manual = (int)reader["manual"];
        var scheduled = (int)reader["scheduled"];
        var oldest = Timestamp(reader, "oldest");
        var choices = reader["choices"] is string json
            ? ReadChoices(json)
            : [];
        var rows = ImmutableArray.CreateBuilder<Run>();
        if (reader["event_id"] is Guid)
        {
            do
            {
                rows.Add(Map(reader));
            } while (await reader.ReadAsync(token));
        }

        return new(rows.ToImmutable(), manual, scheduled, oldest, choices);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<PortalName, Statistics>> PortalsAsync(HistoryFilter filter,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(filter);
        await using var command = _pool.CreateCommand();
        var where = Conditions(command, filter);
        command.CommandText = $"""
            SELECT portal, {OUTCOMES}, {MEASUREMENTS} FROM keepwarm_metrics
            WHERE {where} GROUP BY portal ORDER BY portal
            """;
        var totals = ImmutableDictionary.CreateBuilder<PortalName, Statistics>();
        await using var reader = await command.ExecuteReaderAsync(token);
        while (await reader.ReadAsync(token))
        {
            totals.Add(new((string)reader["portal"]), ReadTotals(reader).Statistics);
        }

        return totals.ToImmutable();
    }

    /// <inheritdoc/>
    public Task<Timeline> TimelineAsync(HistoryFilter filter, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(filter);
        return TimelineReader.ReadAsync(_pool, filter, token);
    }

    /// <inheritdoc/>
    public async Task<IncidentSummary> IncidentsAsync(HistoryFilter filter, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(filter);
        await using var query = _pool.CreateCommand();
        var where = Conditions(query, filter);
        query.CommandText = $"""
            SELECT count(DISTINCT job_id) FILTER (WHERE outcome='failure')::int AS affected,
                count(*) FILTER (WHERE outcome='failure')::int AS failures,
                count(*) FILTER (WHERE recovery)::int AS recoveries,
                count(*) FILTER (WHERE kind='opened')::int AS opened,
                count(*) FILTER (WHERE kind='recovered')::int AS resolved,
                count(*) FILTER (WHERE attempted IS NOT NULL AND delivered IS DISTINCT FROM true)::int AS unconfirmed,
                max(event_time) FILTER (WHERE outcome='failure') AS latest
            FROM keepwarm_metrics LEFT JOIN keepwarm_notifications USING(event_id) WHERE {where}
            """;
        await using var reader = await query.ExecuteReaderAsync(token);
        _ = await reader.ReadAsync(token);
        return new((int)reader["affected"], (int)reader["failures"], (int)reader["recoveries"],
            (int)reader["opened"], (int)reader["resolved"], (int)reader["unconfirmed"], Timestamp(reader, "latest"));
    }

    /// <inheritdoc/>
    public async Task<RunTotals> TotalsAsync(HistoryFilter filter, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(filter);
        await using var command = _pool.CreateCommand();
        var where = Conditions(command, filter);
        command.CommandTimeout = Math.Max(command.CommandTimeout, REPORT_TIMEOUT_SECONDS);
        command.CommandText = $"SELECT {OUTCOMES}, {MEASUREMENTS} FROM keepwarm_metrics WHERE {where}";
        await using var reader = await command.ExecuteReaderAsync(token);
        _ = await reader.ReadAsync(token);
        return ReadTotals(reader);
    }

    /// <inheritdoc/>
    public async Task<UptimeReport> UptimeAsync(DateTimeOffset until, DateTimeOffset cutoff,
        IReadOnlyList<JobId> jobs, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(jobs);
        await using var query = _pool.CreateCommand();
        _ = query.Parameters.AddWithValue("cutoff", cutoff);
        _ = query.Parameters.AddWithValue("start", until.AddHours(-PublishedDashboard.HOURS));
        _ = query.Parameters.AddWithValue("until", until);
        // Get current scheduled evidence in the same round trip, without individual runs.
        query.CommandText = """
            SELECT m.job_id, floor(extract(epoch FROM m.event_time - @start) /
                extract(epoch FROM interval '1 hour'))::int AS bucket,
                count(*) FILTER (WHERE m.outcome='success')::int AS successes,
                count(*)::int AS attempts
            FROM keepwarm_metrics m JOIN keepwarm_jobs j ON j.id=m.job_id
            WHERE m.job_id=ANY(@ids) AND m.revision>=j.health_revision AND m.due IS NOT NULL
              AND m.event_time>=greatest(@start,@cutoff) AND m.event_time<@until
              AND m.outcome IN ('success','failure')
            GROUP BY m.job_id,bucket;
            """ + ActivitySql(query, "false", jobs);
        await using var reader = await query.ExecuteReaderAsync(token);
        var buckets = ImmutableArray.CreateBuilder<UptimeBucket>();
        while (await reader.ReadAsync(token))
        {
            buckets.Add(new(new((Guid)reader["job_id"]), (int)reader["bucket"],
                new((int)reader["successes"], (int)reader["attempts"])));
        }

        _ = await reader.NextResultAsync(token);
        var activity = await ReadActivityAsync(reader, token, includeRisks: false);
        return new(activity.Schedules, buckets.ToImmutable());
    }

    /// <inheritdoc/>
    public async Task<JobActivity> ActivityAsync(HistoryFilter filter,
        IReadOnlyList<JobId> jobs, CancellationToken token, DateTimeOffset? cutoff = null)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(jobs);
        await using var command = _pool.CreateCommand();
        _ = command.Parameters.AddWithValue("cutoff", cutoff ?? filter.Period.From);
        command.CommandText = RiskReader.Include(ActivitySql(command, Conditions(command, filter), jobs));
        await using var reader = await command.ExecuteReaderAsync(token);
        return await ReadActivityAsync(reader, token);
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
        var activity = RiskReader.Include(ActivitySql(command, where, jobs));
        _ = command.Parameters.AddWithValue("cutoff", cutoff);
        var stepSeconds = (int)filter.Period.Step.TotalSeconds;
        _ = command.Parameters.AddWithValue("step", stepSeconds);
        command.CommandTimeout = Math.Max(command.CommandTimeout, REPORT_TIMEOUT_SECONDS);
        command.CommandText = $"""
            WITH buckets AS (
                SELECT date_bin(@step * interval '1 second', event_time, 'epoch'::timestamptz) AS bucket,
                       {OUTCOMES}
                FROM keepwarm_metrics WHERE {where} GROUP BY bucket
            )
            SELECT stats.*, b.bucket, b.ok AS successes, b.failed AS failures, b.skipped AS skips,
                   coalesce(sum(b.ok) OVER (),0)::int AS ok,
                   coalesce(sum(b.failed) OVER (),0)::int AS failed,
                   coalesce(sum(b.skipped) OVER (),0)::int AS skipped
            FROM (
                SELECT {MEASUREMENTS}, {OLDEST} FROM keepwarm_metrics WHERE {where}
            ) stats LEFT JOIN buckets b ON true;
            {activity}
            """;
        await using var reader = await command.ExecuteReaderAsync(token);
        _ = await reader.ReadAsync(token);
        var totals = ReadTotals(reader);
        var oldest = Timestamp(reader, "oldest");
        var buckets = ImmutableArray.CreateBuilder<Bucket>();
        do
        {
            if (Timestamp(reader, "bucket") is { } start)
            {
                buckets.Add(new(start.ToUnixTimeSeconds() / stepSeconds, (int)reader["successes"],
                    (int)reader["failures"], (int)reader["skips"]));
            }
        } while (await reader.ReadAsync(token));

        _ = await reader.NextResultAsync(token);
        var recent = await ReadActivityAsync(reader, token);
        await reader.CloseAsync();
        await transaction.CommitAsync(token);
        return new(totals, oldest, buckets.ToImmutable(), recent);
    }

    private static string PageSql(NpgsqlCommand command, HistoryFilter filter)
    {
        var where = Conditions(command, filter);
        if (filter.Before.HasValue)
        {
            where += " AND (event_time,event_id) < (@before,@tie)";
            _ = command.Parameters.AddWithValue("before", filter.Before.Value);
            _ = command.Parameters.AddWithValue("tie", filter.Tie!.Value.Value);
        }

        _ = command.Parameters.AddWithValue("size", HistoryFilter.LIMIT + 1);
        return $"SELECT * FROM keepwarm_metrics WHERE {where} " +
            "ORDER BY event_time DESC, event_id DESC LIMIT @size";
    }

    private static string ActivitySql(NpgsqlCommand command, string where,
        IReadOnlyList<JobId> jobs)
    {
        _ = command.Parameters.AddWithValue("ids", jobs.Select(j => j.Value).ToArray());
        _ = command.Parameters.AddWithValue("marks", JobActivity.LIMIT);
        return $"""
            SELECT m.*, j.id AS schedule_id, slot.event_id AS slot_id, slot.due AS slot_due,
                   slot.outcome AS slot_outcome, slot.reason AS slot_reason, slot.revision AS slot_revision,
                   attempt.outcome AS attempt_outcome, attempt.reason AS attempt_reason,
                   attempt.started AS last_attempt, success.event_time AS last_success, missed.streak
            FROM unnest(@ids) j(id)
            LEFT JOIN keepwarm_jobs d ON d.id=j.id
            LEFT JOIN LATERAL (
                SELECT event_id,due,outcome,reason,revision FROM keepwarm_metrics
                WHERE {SCHEDULE}
                ORDER BY due DESC,event_id DESC LIMIT 1
            ) slot ON true
            LEFT JOIN LATERAL (
                SELECT started,outcome,reason FROM keepwarm_metrics WHERE {SCHEDULE} AND outcome<>'skipped'
                ORDER BY due DESC,event_id DESC LIMIT 1
            ) attempt ON true
            LEFT JOIN LATERAL (
                SELECT event_time FROM keepwarm_metrics WHERE {SCHEDULE} AND outcome='success'
                ORDER BY due DESC,event_id DESC LIMIT 1
            ) success ON true
            LEFT JOIN LATERAL (
                SELECT count(*)::int AS streak FROM keepwarm_metrics
                WHERE {SCHEDULE} AND outcome='skipped' AND reason<>'maintenance'
                AND revision>=coalesce(d.cadence_revision,1)
                  AND due>coalesce((
                    SELECT due FROM keepwarm_metrics WHERE {SCHEDULE}
                    AND (outcome<>'skipped' OR reason='maintenance')
                    ORDER BY due DESC,event_id DESC LIMIT 1
                ), '-infinity'::timestamptz)
            ) missed ON slot.outcome='skipped'
            LEFT JOIN LATERAL (
                SELECT * FROM keepwarm_metrics
                WHERE job_id=j.id AND revision>=coalesce(d.health_revision,1) AND {where}
                ORDER BY event_time DESC, event_id DESC LIMIT @marks
            ) m ON true
            """;
    }

    private static RunTotals ReadTotals(NpgsqlDataReader reader)
    {
        var ok = (int)reader["ok"];
        var failed = (int)reader["failed"];
        var totals = new Statistics(ok, failed, (int)reader["skipped"], (int)reader["cancelled"],
            reader["mean"] is double mean ? Math.Round(mean, 1) : null, reader["p95"] as long?);
        var scheduled = (int)reader["scheduled"];
        return new(totals, (int)reader["manual"],
            new(scheduled, (int)reader["passed_slots"], (int)reader["missed_slots"]));
    }

    private static async Task<JobActivity> ReadActivityAsync(NpgsqlDataReader reader,
        CancellationToken token, bool includeRisks = true)
    {
        var marks = ImmutableArray.CreateBuilder<Run>();
        var schedules = ImmutableDictionary.CreateBuilder<JobId, ScheduleEvidence>();
        var risks = ImmutableDictionary.CreateBuilder<JobId, RiskEvidence>();
        while (await reader.ReadAsync(token))
        {
            if (reader["event_id"] is Guid)
            {
                marks.Add(Map(reader));
            }

            var job = new JobId((Guid)reader["schedule_id"]);
            if (includeRisks && reader["risk_revision"] is long)
            {
                risks.Add(job, RiskReader.Read(reader));
            }
            if (!schedules.ContainsKey(job) && reader["slot_id"] is Guid id)
            {
                schedules.Add(job, new(new(id), Timestamp(reader, "slot_due")!.Value,
                    new((string)reader["slot_outcome"]), reader["slot_reason"] is string reason ? new(reason) : null,
                    Timestamp(reader, "last_attempt"), Timestamp(reader, "last_success"),
                    reader["streak"] as int? ?? 0)
                {
                    SlotRevision = new((long)reader["slot_revision"]),
                    AttemptOutcome = reader["attempt_outcome"] is string outcome ? new(outcome) : null,
                    AttemptReason = reader["attempt_reason"] is string error ? new(error) : null
                });
            }
        }

        return new(marks.ToImmutable())
        {
            Schedules = schedules.ToImmutable(),
            Risks = risks.ToImmutable()
        };
    }

    /// <inheritdoc/>
    public async Task<ImmutableArray<Health>> RestoreAsync(DateTimeOffset cutoff,
        CancellationToken token)
    {
        await using var command = _pool.CreateCommand("""
            SELECT latest.*, s.last_ok, f.last_fail, n.streak FROM keepwarm_jobs j
            CROSS JOIN LATERAL (
                SELECT * FROM keepwarm_metrics WHERE job_id=j.id AND revision>=j.health_revision AND event_time>=@cutoff
                    AND outcome IN ('success','failure')
                ORDER BY event_time DESC,event_id DESC LIMIT 1
            ) latest
            LEFT JOIN LATERAL (
                SELECT event_time AS last_ok, event_id AS ok_id FROM keepwarm_metrics
                WHERE job_id=j.id AND revision>=j.health_revision AND outcome='success' AND event_time>=@cutoff
                ORDER BY event_time DESC,event_id DESC LIMIT 1
            ) s ON true
            CROSS JOIN LATERAL (
                SELECT max(event_time) AS last_fail FROM keepwarm_metrics
                WHERE job_id=j.id AND revision>=j.health_revision AND outcome='failure' AND event_time>=@cutoff
            ) f
            CROSS JOIN LATERAL (
                SELECT ARRAY(
                    SELECT event_time FROM keepwarm_metrics
                    WHERE job_id=j.id AND revision>=j.health_revision AND outcome='failure' AND event_time>=@cutoff
                        AND (s.last_ok IS NULL OR (event_time,event_id)>(s.last_ok,s.ok_id))
                    ORDER BY event_time,event_id
                ) AS streak
            ) n
            """);
        _ = command.Parameters.AddWithValue("cutoff", cutoff);
        await using var reader = await command.ExecuteReaderAsync(token);
        var rows = ImmutableArray.CreateBuilder<Health>();
        while (await reader.ReadAsync(token))
        {
            var latest = Map(reader);
            rows.Add(new(latest.JobId, latest, Timestamp(reader, "last_ok"),
                Timestamp(reader, "last_fail"),
                [.. reader.GetFieldValue<DateTime[]>(reader.GetOrdinal("streak"))
                    .Select(time => time.Ticks)]));
        }
        return rows.ToImmutable();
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

    private static async Task<Retention> ReadPolicyAsync(NpgsqlCommand query,
        CancellationToken token)
    {
        await using var reader = await query.ExecuteReaderAsync(token);
        if (!await reader.ReadAsync(token))
        {
            throw new RejectedException(RejectionCode.Stale);
        }

        return new(new((int)reader["metrics_retention_days"]), Timestamp(reader, "coverage_start")!.Value,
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

    /// <summary>
    /// Restores the canonical metric used by reports and incident evaluation.
    /// </summary>
    /// <param name="row">
    /// Persisted metric with database timestamp precision.
    /// </param>
    internal static Run Map(NpgsqlDataReader row)
    {
        var outcome = (string)row["outcome"];
        var skipped = outcome == RunOutcome.SKIPPED;
        var reason = outcome switch
        {
            RunOutcome.FAILURE => row["reason"] as string ?? RunError.UNSPECIFIED,
            RunOutcome.CANCELLED => RunError.CANCELLED,
            RunOutcome.SUCCESS => null,
            _ => row["reason"] as string
        };
        var start = Timestamp(row, "started");
        var finish = Timestamp(row, "finished");
        // Before v1.14.2 a backwards clock step could invalidate the wall-clock
        // start. Keep the completion, elapsed duration and original database row.
        if (start > finish)
        {
            start = null;
        }
        return new(new((Guid)row["event_id"]), new((Guid)row["job_id"]),
            new((long)row["revision"]), new((string)row["name"]), new((string)row["description"]),
            new((string)row["method"]), new((string)row["safe_url"]), new((int)row["timeout_seconds"]),
            Timestamp(row, "due"), start, finish,
            skipped ? null : new(row["code"] as int?, reason, (long)row["duration_ms"], row["retries"] as int? ?? 0)
            {
                CertificateExpires = Timestamp(row, "certificate_expires")
            },
            skipped ? new(reason) : null, (bool)row["recovery"], new((string)row["portal"]))
        {
            InMaintenance = row["in_maintenance"] as bool?
        };
    }

    private static string Range(HistoryFilter filter) =>
        "event_time>=@since AND event_time<@until" + (filter.Portal == null ? "" : " AND portal=@portal");

    private static string Conditions(NpgsqlCommand command, HistoryFilter filter)
    {
        var where = Range(filter);
        _ = command.Parameters.AddWithValue("since", filter.Period.From);
        _ = command.Parameters.AddWithValue("until", filter.Period.To);
        if (filter.Job is { } job)
        {
            where += " AND job_id=@job";
            _ = command.Parameters.AddWithValue("job", job.Value);
        }
        if (filter.MinRevision is { } revision)
        {
            where += " AND revision>=@min_revision";
            _ = command.Parameters.AddWithValue("min_revision", revision.Value);
        }

        if (filter.Run is { } run)
        {
            where += " AND event_id=@run";
            _ = command.Parameters.AddWithValue("run", run.Value);
        }
        if (filter.Portal is { } portal)
        {
            _ = command.Parameters.AddWithValue("portal", portal.Value);
        }
        if (filter.Outcome != null)
        {
            where += " AND outcome=@outcome";
            _ = command.Parameters.AddWithValue("outcome", filter.Outcome.Value);
        }
        if (filter.Code != null)
        {
            where += " AND code=@code";
            _ = command.Parameters.AddWithValue("code", filter.Code.Value);
        }
        return where + (filter.Trigger?.Value switch
        {
            null => "",
            "manual" => " AND due IS NULL",
            "scheduled" => " AND due IS NOT NULL",
            _ => throw new InvalidFieldException("trigger", "Use manual or scheduled.")
        });
    }

    private static ImmutableArray<HistoryChoice> ReadChoices(string json)
    {
        using var data = JsonDocument.Parse(json);
        return [.. data.RootElement.EnumerateArray().Select(c => new HistoryChoice(
            new(c.GetProperty("Id").GetGuid()), new(c.GetProperty("Name").GetString()),
            new(c.GetProperty("Portal").GetString())))];
    }

    private const int REPORT_TIMEOUT_SECONDS = 180;
    // The filter catalogue covers the whole time range even on an empty or filtered page.
    // Send it only once, on the first row of the ordered result.
    private const string CHOICES = """
        SELECT json_agg(json_build_object('Id',g.job_id,'Name',label.name,'Portal',g.portal)
                        ORDER BY g.latest DESC,label.event_id DESC)
        FROM grouped g CROSS JOIN LATERAL (
            SELECT name,event_id FROM keepwarm_metrics
            WHERE job_id=g.job_id AND event_time=g.latest AND portal=g.portal
            ORDER BY event_id DESC LIMIT 1
        ) label
        """;
    private const string OLDEST = """
        (SELECT min(event_time) FROM keepwarm_metrics WHERE event_time>=@cutoff) AS oldest
        """;
    private const string SCHEDULE = """
        job_id=j.id AND revision>=coalesce(d.health_revision,1)
        AND due IS NOT NULL AND event_time>=@cutoff
        """;
    private const string TRIGGERS = """
        count(*) FILTER (WHERE due IS NULL)::int AS manual,
        count(*) FILTER (WHERE due IS NOT NULL AND outcome<>'skipped')::int AS scheduled
        """;
    private const string OUTCOMES = """
        count(*) FILTER (WHERE outcome='success')::int AS ok,
        count(*) FILTER (WHERE outcome='failure')::int AS failed,
        count(*) FILTER (WHERE outcome='skipped')::int AS skipped
        """;
    private const string MEASUREMENTS = $"""
        count(*) FILTER (WHERE due IS NOT NULL AND outcome='success')::int AS passed_slots,
        count(*) FILTER (WHERE due IS NOT NULL AND outcome='skipped'
            AND reason<>'maintenance')::int AS missed_slots,
        count(*) FILTER (WHERE outcome='cancelled')::int AS cancelled,
        avg(duration_ms::float8) FILTER (WHERE outcome IN ('success','failure')) AS mean,
        percentile_disc(0.95) WITHIN GROUP (ORDER BY duration_ms)
            FILTER (WHERE outcome IN ('success','failure')) AS p95,
        {TRIGGERS}
        """;
    private const string INSERT = """
        SET LOCAL keepwarm.domain_incidents = 'on';
        SELECT alerts_enabled, failure_threshold,
            greatest(history_floor, now() - metrics_retention_days * interval '24 hours') AS floor_at
        FROM keepwarm_settings FOR SHARE;
        SELECT id, health_revision FROM keepwarm_jobs
        WHERE id=ANY(@jobs)
        ORDER BY id FOR UPDATE;
        WITH accepted AS (
            INSERT INTO keepwarm_metrics
            SELECT * FROM jsonb_populate_recordset(NULL::keepwarm_metrics, CAST(@rows AS jsonb))
            ON CONFLICT (event_id) DO NOTHING
            RETURNING *
        ), advanced AS (
            UPDATE keepwarm_jobs j
            SET next_due=d.deadline
            FROM (
                SELECT a.job_id, max(a.due) + make_interval(secs => j.interval_seconds) AS deadline
                FROM accepted a JOIN keepwarm_jobs j ON j.id=a.job_id
                WHERE j.enabled AND a.due IS NOT NULL AND a.revision >= j.cadence_revision
                GROUP BY a.job_id,j.interval_seconds
            ) d
            WHERE j.id=d.job_id AND (j.next_due IS NULL OR j.next_due < d.deadline)
        )
        SELECT a.*, coalesce(in_maintenance, EXISTS (
            SELECT FROM keepwarm_maintenance w WHERE w.portal=a.portal
                AND w.starts <= a.event_time AND w.ends > a.event_time)) AS muted
        FROM accepted a WHERE (SELECT alerts_enabled FROM keepwarm_settings);
        SELECT job_id, failures, opened, opening_id, last_failure_id FROM keepwarm_incidents
        WHERE job_id=ANY(@jobs) AND (SELECT alerts_enabled FROM keepwarm_settings)
        ORDER BY job_id FOR UPDATE
        """;
    private readonly NpgsqlDataSource _pool;
}
