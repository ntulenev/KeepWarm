using System.Collections.Immutable;

using KeepWarm.Models;

using Npgsql;

namespace KeepWarm.Persistence;

/// <summary>
/// Persists operational settings and the durable notification queue.
/// </summary>
public sealed class PortalStore : IPortalBackend
{
    /// <summary>
    /// Accesses the shared connection pool.
    /// </summary>
    /// <param name="pool">
    /// Host-owned PostgreSQL data source.
    /// </param>
    public PortalStore(IDatabasePool pool)
    {
        ArgumentNullException.ThrowIfNull(pool);
        _pool = pool.DataSource;
    }

    /// <inheritdoc/>
    public async Task<RiskPolicy> RisksAsync(CancellationToken token)
    {
        await using var query = _pool.CreateCommand("""
            SELECT risk_revision,warning_days,critical_days,slow_checks FROM keepwarm_settings
            """);
        await using var row = await query.ExecuteReaderAsync(token);
        _ = await row.ReadAsync(token);
        return new(new((long)row["risk_revision"]), (int)row["warning_days"],
            (int)row["critical_days"], (int)row["slow_checks"]);
    }

    /// <inheritdoc/>
    public async Task SaveRisksAsync(RiskPolicy policy, AuditActor actor, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(actor);
        await using var command = _pool.CreateCommand("""
            WITH changed AS (
                UPDATE keepwarm_settings SET risk_revision=@version,warning_days=@warning,
                    critical_days=@critical,slow_checks=@checks
                WHERE risk_revision=@version-1
                RETURNING *
            )
            INSERT INTO keepwarm_changes(actor,action,detail)
            SELECT @actor,'risks',concat('warning days=',warning_days,' critical days=',critical_days,
                ' slow checks=',slow_checks,' version=',risk_revision) FROM changed
            """);
        _ = command.Parameters.AddWithValue("version", policy.Revision.Value);
        _ = command.Parameters.AddWithValue("warning", policy.WarningDays);
        _ = command.Parameters.AddWithValue("critical", policy.CriticalDays);
        _ = command.Parameters.AddWithValue("checks", policy.SlowChecks);
        _ = command.Parameters.AddWithValue("actor", actor.Value);
        if (await command.ExecuteNonQueryAsync(token) != 1)
        {
            throw new RejectedException(RejectionCode.Stale);
        }
    }

    /// <inheritdoc/>
    public async Task<ImmutableArray<Maintenance>> WindowsAsync(CancellationToken token)
    {
        await using var query = _pool.CreateCommand("SELECT * FROM keepwarm_maintenance");
        await using var reader = await query.ExecuteReaderAsync(token);
        var windows = ImmutableArray.CreateBuilder<Maintenance>();
        while (await reader.ReadAsync(token))
        {
            windows.Add(new(new((string)reader["portal"]), new DateTimeOffset((DateTime)reader["starts"]),
                new DateTimeOffset((DateTime)reader["ends"]), (bool)reader["announce"]));
        }

        return windows.ToImmutable();
    }

    /// <inheritdoc/>
    public async Task WindowAsync(PortalName portal, Maintenance? window, AuditActor actor, CancellationToken token)
    {
        await using var query = _pool.CreateCommand();
        _ = query.Parameters.AddWithValue("portal", portal.Value);
        query.CommandText = "DELETE FROM keepwarm_maintenance WHERE portal=@portal";
        if (window != null)
        {
            query.CommandText = """
                INSERT INTO keepwarm_maintenance(portal,starts,ends,announce) VALUES (@portal,@starts,@ends,@announce)
                ON CONFLICT (portal) DO UPDATE SET starts=@starts, ends=@ends, announce=@announce
                """;
            _ = query.Parameters.AddWithValue("announce", window.Announce);
            _ = query.Parameters.AddWithValue("starts", window.Starts);
            _ = query.Parameters.AddWithValue("ends", window.Ends);
        }
        query.CommandText += """
            ;
            INSERT INTO keepwarm_changes(actor, action, detail) VALUES (@actor, 'maintenance', @detail)
            """;
        ArgumentNullException.ThrowIfNull(actor);
        _ = query.Parameters.AddWithValue("actor", actor.Value);
        _ = query.Parameters.AddWithValue("detail", window == null ? portal.Value + " cleared" :
            $"{portal.Value} {window.Starts:u} to {window.Ends:u} announced={window.Announce}");
        _ = await query.ExecuteNonQueryAsync(token);
    }

    /// <inheritdoc/>
    public async Task<AlertRule> AlertsAsync(CancellationToken token)
    {
        await using var query = _pool.CreateCommand("""
            WITH policy AS (
                SELECT *, greatest(history_floor, now()-metrics_retention_days*interval '24 hours') AS floor_at
                FROM keepwarm_settings
            )
            SELECT alerts_enabled, failure_threshold, daily_since, weekly_since, notify_missed, notify_resumed,
                notify_certificates,
                (SELECT count(*) FROM keepwarm_notifications n JOIN keepwarm_metrics m USING (event_id)
                    JOIN keepwarm_jobs j ON j.id=m.job_id AND m.revision>=j.health_revision
                    WHERE attempted IS NULL AND m.event_time>=floor_at) AS pending,
                (SELECT count(*) FROM keepwarm_notifications JOIN keepwarm_metrics USING (event_id)
                    WHERE attempted IS NOT NULL AND delivered IS DISTINCT FROM true AND event_time>=floor_at) +
                (SELECT count(*) FROM keepwarm_digests
                    WHERE delivered IS DISTINCT FROM true AND last_end>=floor_at) +
                (SELECT count(*) FROM keepwarm_tls_events t WHERE t.event_time>=floor_at
                    AND (SELECT bool_and(r.outcome='accepted') FROM keepwarm_receipts r
                        WHERE r.delivery_key=t.delivery_key) IS DISTINCT FROM true) AS failed
            FROM policy
            """);
        await using var reader = await query.ExecuteReaderAsync(token);
        _ = await reader.ReadAsync(token);
        return new((bool)reader["alerts_enabled"], new((int)reader["failure_threshold"]),
            (long)reader["pending"], (long)reader["failed"],
            reader["daily_since"] is DateTime, reader["weekly_since"] is DateTime,
            (bool)reader["notify_missed"], (bool)reader["notify_resumed"], (bool)reader["notify_certificates"]);
    }

    /// <inheritdoc/>
    public async Task AlertsAsync(AlertPreferences preferences, AuditActor actor, CancellationToken token)
    {
        await using var query = _pool.CreateCommand("""
            UPDATE keepwarm_settings SET alerts_enabled=@enabled, failure_threshold=@threshold,
                notify_missed=coalesce(@missed,notify_missed),
                notify_resumed=coalesce(@resumed,notify_resumed),
                notify_certificates=coalesce(@certificates,notify_certificates),
                daily_since=CASE WHEN @daily THEN coalesce(daily_since,now())
                    WHEN NOT @daily THEN NULL ELSE daily_since END,
                weekly_since=CASE WHEN @weekly THEN coalesce(weekly_since,now())
                    WHEN NOT @weekly THEN NULL ELSE weekly_since END;
            DELETE FROM keepwarm_incidents WHERE NOT @enabled;
            DELETE FROM keepwarm_notifications WHERE NOT @enabled AND attempted IS NULL;
            INSERT INTO keepwarm_changes(actor,action,detail)
            SELECT @actor,'notifications',concat('enabled=',alerts_enabled,', threshold=',failure_threshold,
                ', daily=',daily_since IS NOT NULL,', weekly=',weekly_since IS NOT NULL,
                ', missed=',notify_missed,', resumed=',notify_resumed,', certificates=',notify_certificates)
            FROM keepwarm_settings
            """);
        ArgumentNullException.ThrowIfNull(preferences);
        ArgumentNullException.ThrowIfNull(actor);
        _ = query.Parameters.AddWithValue("actor", actor.Value);
        _ = query.Parameters.AddWithValue("enabled", preferences.Enabled);
        _ = query.Parameters.AddWithValue("threshold", preferences.Threshold.Value);
        _ = query.Parameters.AddWithValue("daily", NpgsqlTypes.NpgsqlDbType.Boolean, (object?)preferences.Daily ?? DBNull.Value);
        _ = query.Parameters.AddWithValue("certificates", NpgsqlTypes.NpgsqlDbType.Boolean,
            (object?)preferences.Certificates ?? DBNull.Value);
        _ = query.Parameters.AddWithValue("resumed", NpgsqlTypes.NpgsqlDbType.Boolean,
            (object?)preferences.Resumed ?? DBNull.Value);
        _ = query.Parameters.AddWithValue("missed", NpgsqlTypes.NpgsqlDbType.Boolean, (object?)preferences.Missed ?? DBNull.Value);
        _ = query.Parameters.AddWithValue("weekly", NpgsqlTypes.NpgsqlDbType.Boolean, (object?)preferences.Weekly ?? DBNull.Value);
        _ = await query.ExecuteNonQueryAsync(token);
    }

    /// <inheritdoc/>
    public async Task<Notice?> ClaimAsync(IReadOnlyList<PortalName> blocked, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(blocked);
        await using var query = _pool.CreateCommand("""
            WITH candidate AS (
                SELECT n.event_id FROM keepwarm_notifications n
                JOIN keepwarm_metrics m USING (event_id)
                JOIN keepwarm_jobs j ON j.id=m.job_id AND m.revision>=j.health_revision
                CROSS JOIN keepwarm_settings
                WHERE alerts_enabled AND attempted IS NULL
                    AND NOT (m.portal=ANY(@blocked))
                    AND event_time>=greatest(history_floor, now()-metrics_retention_days*interval '24 hours')
                    AND NOT EXISTS (SELECT FROM keepwarm_maintenance w WHERE w.portal=m.portal
                        AND starts<=now() AND ends>now())
                ORDER BY sequence LIMIT 1 FOR UPDATE OF n SKIP LOCKED
            )
            UPDATE keepwarm_notifications n SET attempted=now() FROM candidate c, keepwarm_metrics m
            WHERE n.event_id=c.event_id AND c.event_id=m.event_id
            RETURNING n.event_id,n.kind,m.job_id,m.portal,m.event_time
            """);
        _ = query.Parameters.AddWithValue("blocked", blocked.Select(p => p.Value).ToArray());
        await using var reader = await query.ExecuteReaderAsync(token);
        if (!await reader.ReadAsync(token))
        {
            return null;
        }

        return new(new((Guid)reader["event_id"]), new((Guid)reader["job_id"]),
            new((string)reader["portal"]),
            new((string)reader["kind"]), new DateTimeOffset((DateTime)reader["event_time"]));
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
    public async Task<bool> ReserveAsync(DigestCadence cadence, DateTimeOffset until, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(cadence);
        await using var query = _pool.CreateCommand("""
            INSERT INTO keepwarm_digests(cadence,last_end)
                SELECT @cadence,@end FROM keepwarm_settings
                WHERE (CASE WHEN @weekly THEN weekly_since ELSE daily_since END) < @end
            ON CONFLICT(cadence) DO UPDATE SET last_end=excluded.last_end, delivered=NULL
                WHERE keepwarm_digests.last_end < excluded.last_end
            """);
        _ = query.Parameters.AddWithValue("cadence", cadence.Value);
        _ = query.Parameters.AddWithValue("weekly", cadence == DigestCadence.Weekly);
        _ = query.Parameters.AddWithValue("end", until);
        return await query.ExecuteNonQueryAsync(token) == 1;
    }

    /// <inheritdoc/>
    public async Task RecordAsync(DigestCadence cadence, DateTimeOffset until, bool success, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(cadence);
        await using var query = _pool.CreateCommand("""
            UPDATE keepwarm_digests SET delivered=@success WHERE cadence=@cadence AND last_end=@end
            """);
        _ = query.Parameters.AddWithValue("cadence", cadence.Value);
        _ = query.Parameters.AddWithValue("end", until);
        _ = query.Parameters.AddWithValue("success", success);
        _ = await query.ExecuteNonQueryAsync(token);
    }

    /// <inheritdoc/>
    public async Task ReserveAsync(DeliveryEvent item, IReadOnlyList<DeliveryChannel> channels, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(item);
        await using var query = _pool.CreateCommand("""
            INSERT INTO keepwarm_receipts(delivery_key,kind,event_time,channel)
            SELECT @key,@kind,@time,unnest(@channels)
            """);
        _ = query.Parameters.AddWithValue("key", item.Key.Value);
        _ = query.Parameters.AddWithValue("kind", item.Kind.Value);
        _ = query.Parameters.AddWithValue("time", item.Time);
        ArgumentNullException.ThrowIfNull(channels);
        _ = query.Parameters.AddWithValue("channels", channels.Select(c => c.Value).ToArray());
        _ = await query.ExecuteNonQueryAsync(token);
    }

    /// <inheritdoc/>
    public async Task CompleteAsync(DeliveryKey key, DeliveryChannel channel, DeliveryOutcome outcome, CancellationToken token)
    {
        await using var query = _pool.CreateCommand("""
            UPDATE keepwarm_receipts SET outcome=@outcome, completed=now()
            WHERE delivery_key=@key AND channel=@channel AND completed IS NULL
            """);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(channel);
        ArgumentNullException.ThrowIfNull(outcome);
        _ = query.Parameters.AddWithValue("key", key.Value);
        _ = query.Parameters.AddWithValue("channel", channel.Value);
        _ = query.Parameters.AddWithValue("outcome", outcome.Value);
        _ = await query.ExecuteNonQueryAsync(token);
    }

    /// <inheritdoc/>
    public async Task<DashboardPublication> PublicationAsync(CancellationToken token)
    {
        await using var query = _pool.CreateCommand("""
            SELECT dashboard_published,publication_version,job_id,public_name,public_portal
            FROM keepwarm_settings LEFT JOIN keepwarm_dashboard_jobs ON true
            """);
        await using var reader = await query.ExecuteReaderAsync(token);
        _ = await reader.ReadAsync(token);
        var enabled = (bool)reader["dashboard_published"];
        var version = new PublicationVersion((long)reader["publication_version"]);
        var jobs = ImmutableArray.CreateBuilder<PublicListing>();
        do
        {
            if (reader["job_id"] is Guid id)
            {
                jobs.Add(new(new(id), new((string)reader["public_name"]), new((string)reader["public_portal"])));
            }
        } while (await reader.ReadAsync(token));

        return new(enabled && jobs.Count > 0, version, jobs.ToImmutable());
    }

    /// <inheritdoc/>
    public async Task PublishAsync(DashboardPublication publication, AuditActor actor, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(publication);
        ArgumentNullException.ThrowIfNull(actor);
        await using var connection = await _pool.OpenConnectionAsync(token);
        await using var transaction = await connection.BeginTransactionAsync(token);
        await using var update = connection.CreateCommand();
        update.CommandText = """
            UPDATE keepwarm_settings SET dashboard_published=@enabled,publication_version=@version
            WHERE publication_version=@version-1
            """;
        _ = update.Parameters.AddWithValue("enabled", publication.Enabled);
        _ = update.Parameters.AddWithValue("version", publication.Version.Value);
        if (await update.ExecuteNonQueryAsync(token) != 1)
        {
            throw new RejectedException(RejectionCode.Stale);
        }

        await using var save = connection.CreateCommand();
        save.CommandText = """
            DELETE FROM keepwarm_dashboard_jobs;
            INSERT INTO keepwarm_dashboard_jobs(job_id,public_name,public_portal)
                SELECT * FROM unnest(@ids,@names,@portals);
            INSERT INTO keepwarm_changes(actor,action,detail)
                SELECT @actor,'publication',concat('published=',dashboard_published,
                    ' jobs=',cardinality(@ids),' version=',publication_version) FROM keepwarm_settings
            """;
        _ = save.Parameters.AddWithValue("ids", publication.Jobs.Select(j => j.Job.Value).ToArray());
        _ = save.Parameters.AddWithValue("names", publication.Jobs.Select(j => j.Name.Value).ToArray());
        _ = save.Parameters.AddWithValue("portals", publication.Jobs.Select(j => j.Portal.Value).ToArray());
        _ = save.Parameters.AddWithValue("actor", actor.Value);
        try
        {
            _ = await save.ExecuteNonQueryAsync(token);
            await transaction.CommitAsync(token);
        }
        catch (PostgresException error) when (error.SqlState == PostgresErrorCodes.ForeignKeyViolation)
        {
            throw new RejectedException(RejectionCode.Stale);
        }
    }

    /// <inheritdoc/>
    public async Task<ImmutableArray<MaintenanceSeries>> SeriesAsync(CancellationToken token)
    {
        await using var query = _pool.CreateCommand("SELECT * FROM keepwarm_maintenance_series ORDER BY portal");
        await using var row = await query.ExecuteReaderAsync(token);
        var rules = ImmutableArray.CreateBuilder<MaintenanceSeries>();
        while (await row.ReadAsync(token))
        {
            rules.Add(new(new((string)row["portal"]), new((long)row["revision"]),
                TimeZoneInfo.FindSystemTimeZoneById((string)row["zone"]),
                row.GetFieldValue<TimeOnly>(row.GetOrdinal("local_start")),
                ((int[])row["weekdays"]).Select(day => (DayOfWeek)day),
                TimeSpan.FromMinutes((int)row["duration_minutes"]), (bool)row["enabled"],
                (bool)row["announce"], row["skipped"] as DateTime?));
        }

        return rules.ToImmutable();
    }

    /// <inheritdoc/>
    public async Task SaveSeriesAsync(MaintenanceSeries series, AuditActor actor, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(actor);
        await using var command = _pool.CreateCommand("""
            WITH changed AS (
                INSERT INTO keepwarm_maintenance_series
                    (portal, revision, zone, local_start, weekdays, duration_minutes, enabled, announce, skipped)
                SELECT @portal,@revision,@zone,@local,@days,@minutes,@enabled,@announce,@skipped
                WHERE @revision=1 OR EXISTS (SELECT FROM keepwarm_maintenance_series WHERE portal=@portal)
                ON CONFLICT (portal) DO UPDATE SET revision=@revision,zone=@zone,local_start=@local,
                    weekdays=@days,duration_minutes=@minutes,enabled=@enabled,announce=@announce,skipped=@skipped
                WHERE keepwarm_maintenance_series.revision=@revision-1
                RETURNING portal,revision
            )
            INSERT INTO keepwarm_changes(actor,action,detail)
            SELECT @actor,'maintenance',concat(portal,' recurring v',revision,' enabled=',@enabled,
                ' days=',array_to_string(@days,','),' start=',@local,' ',@zone,' minutes=',@minutes,
                ' announced=',@announce,' skip=',@skipped) FROM changed
            """);
        _ = command.Parameters.AddWithValue("actor", actor.Value);
        _ = command.Parameters.AddWithValue("portal", series.Portal.Value);
        _ = command.Parameters.AddWithValue("revision", series.Revision.Value);
        _ = command.Parameters.AddWithValue("zone", series.Zone.Id);
        _ = command.Parameters.AddWithValue("local", series.Start);
        _ = command.Parameters.AddWithValue("days", series.Days.Select(day => (int)day).ToArray());
        _ = command.Parameters.AddWithValue("minutes", (int)series.Duration.TotalMinutes);
        _ = command.Parameters.AddWithValue("enabled", series.Enabled);
        _ = command.Parameters.AddWithValue("announce", series.Announce);
        _ = command.Parameters.AddWithValue("skipped", NpgsqlTypes.NpgsqlDbType.TimestampTz,
            (object?)series.Skipped ?? DBNull.Value);
        if (await command.ExecuteNonQueryAsync(token) != 1)
        {
            throw new RejectedException(RejectionCode.Stale);
        }
    }

    private readonly NpgsqlDataSource _pool;
}
