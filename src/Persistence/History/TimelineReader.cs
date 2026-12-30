using System.Collections.Immutable;

using KeepWarm.Models;

using Npgsql;

namespace KeepWarm.Persistence;

/// <summary>
/// Loads bounded notification history and resolves only retained evidence.
/// </summary>
internal static class TimelineReader
{
    /// <summary>
    /// Counts the matching stream before expanding channels on the newest page.
    /// </summary>
    /// <param name="pool">
    /// Shared database connection pool.
    /// </param>
    /// <param name="filter">
    /// Selection clamped to global retention.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    internal static async Task<Timeline> ReadAsync(NpgsqlDataSource pool, HistoryFilter filter,
        CancellationToken token)
    {
        await using var connection = await pool.OpenConnectionAsync(token);
        await using var transaction = await connection.BeginTransactionAsync(
            System.Data.IsolationLevel.RepeatableRead, token);
        await using var query = connection.CreateCommand();
        query.CommandText = ACTIVE + QUERY;
        _ = query.Parameters.AddWithValue("from", filter.Period.From);
        _ = query.Parameters.AddWithValue("to", filter.Period.To);
        _ = query.Parameters.AddWithValue("job", NpgsqlTypes.NpgsqlDbType.Uuid,
            (object?)filter.Job?.Value ?? DBNull.Value);
        _ = query.Parameters.AddWithValue("portal", NpgsqlTypes.NpgsqlDbType.Text,
            (object?)filter.Portal?.Value ?? DBNull.Value);
        _ = query.Parameters.AddWithValue("limit", HistoryFilter.LIMIT);
        await using var row = await query.ExecuteReaderAsync(token);
        var active = ImmutableArray.CreateBuilder<ActiveIncident>();
        while (await row.ReadAsync(token))
        {
            active.Add(new(new((Guid)row["job_id"]), new((string)row["name"]), new((string)row["portal"]),
                row["opened"] as DateTime?, row["opening"] is Guid id ? new RunId(id) : null,
                (DateTime)row["failed"], row["failure"] is Guid latest ? new RunId(latest) : null,
                row["delivery"] is string result ? new(result) : null));
        }

        _ = await row.NextResultAsync(token);
        var items = ImmutableArray.CreateBuilder<TimelineEntry>();
        long total = 0, opened = 0, recovered = 0;
        while (await row.ReadAsync(token))
        {
            var key = new DeliveryKey((string)row["delivery_key"]);
            if (items.Count == 0 || items[^1].Key != key)
            {
                total = (long)row["total"];
                opened = (long)row["openings"];
                recovered = (long)row["recoveries"];
                items.Add(new(key, (DateTime)row["event_time"], new((string)row["kind"]),
                    row["job_id"] is Guid job ? new JobId(job) : null, row["name"] is string name ? new(name) : null,
                    row["portal"] is string portal ? new PortalName(portal) : null,
                    new((string)row["state"]), row["opening"] is Guid opening ? new RunId(opening) : null,
                    row["failure"] is Guid failure ? new RunId(failure) : null,
                    row["recovery"] is Guid recovery ? new RunId(recovery) : null, []));
            }

            var channel = new ChannelResult(new((string)row["channel"]), new((string)row["outcome"]),
                row["reserved"] as DateTime?, row["completed"] as DateTime?);
            var entry = items[^1];
            items[^1] = entry with { Channels = entry.Channels.Add(channel) };
        }

        await row.CloseAsync();
        await transaction.CommitAsync(token);
        return new(total, opened, recovered, items.ToImmutable()) { Active = active.ToImmutable() };
    }

    private const string ACTIVE = """
        WITH policy AS (
            SELECT greatest(history_floor, now()-metrics_retention_days*interval '24 hours') AS floor_at
            FROM keepwarm_settings
        )
        SELECT i.job_id,j.name,j.portal,o.event_time AS opened,o.event_id AS opening,
               i.failures[1] AS failed,f.event_id AS failure,
               CASE WHEN n.event_id IS NULL THEN NULL WHEN n.delivered THEN 'accepted'
                    WHEN n.attempted IS NULL THEN 'pending' ELSE 'unknown' END AS delivery
        FROM keepwarm_incidents i JOIN keepwarm_jobs j ON j.id=i.job_id CROSS JOIN policy p
        LEFT JOIN keepwarm_metrics o ON o.event_id=i.opening_id AND o.event_time>=p.floor_at
        LEFT JOIN keepwarm_notifications n ON n.event_id=o.event_id
        LEFT JOIN keepwarm_metrics f ON f.event_id=i.last_failure_id AND f.event_time>=p.floor_at
        WHERE i.opened AND i.failures[1]>=p.floor_at
          AND (@job IS NULL OR @job=i.job_id) AND (@portal IS NULL OR @portal=j.portal)
        ORDER BY failed DESC,i.job_id;
        """;
    private const string QUERY = """
        WITH policy AS (
            SELECT greatest(history_floor, now()-metrics_retention_days*interval '24 hours') AS floor_at
            FROM keepwarm_settings
        ), events AS (
            SELECT n.event_id::text AS delivery_key,n.kind,m.event_time,m.job_id,m.name,m.portal,
                   n.opening_id,n.last_failure_id,n.recovery_id,n.attempted,n.delivered,
                   CASE WHEN n.recovery_id IS NOT NULL OR n.kind='recovered' THEN 'recovered'
                        WHEN j.id IS NULL THEN 'removed'
                        WHEN m.revision<j.health_revision THEN 'superseded'
                        WHEN i.opened AND i.opening_id=n.event_id AND i.failures[1]>=p.floor_at THEN 'open'
                        WHEN n.opening_id IS NULL THEN 'historical'
                        ELSE 'inactive' END AS state
            FROM keepwarm_notifications n JOIN keepwarm_metrics m USING(event_id)
            CROSS JOIN policy p
            LEFT JOIN keepwarm_jobs j ON j.id=m.job_id
            LEFT JOIN keepwarm_incidents i ON i.job_id=m.job_id
            WHERE m.event_time>=@from AND m.event_time<@to
              AND (@job IS NULL OR m.job_id=@job) AND (@portal IS NULL OR m.portal=@portal)
            UNION ALL
            SELECT delivery_key,kind,event_time,job_id,name,portal,
                   NULL,NULL,NULL,event_time,NULL,'delivery'
            FROM keepwarm_tls_events
            WHERE event_time>=@from AND event_time<@to
              AND (@job IS NULL OR @job=job_id) AND (@portal IS NULL OR @portal=portal)
            UNION ALL
            SELECT delivery_key,'missed',event_time,NULL,cardinality(job_ids)||' affected',portal,
                   NULL,NULL,NULL,event_time,NULL,'delivery'
            FROM keepwarm_missed_batches
            WHERE event_time>=@from AND event_time<@to
              AND (@job IS NULL OR @job=ANY(job_ids)) AND (@portal IS NULL OR @portal=portal)
            UNION ALL
            SELECT DISTINCT delivery_key,kind,event_time,NULL::uuid,NULL::text,NULL::text,
                   NULL::uuid,NULL::uuid,NULL::uuid,NULL::timestamptz,NULL::boolean,'delivery'
            FROM keepwarm_receipts WHERE kind IN ('daily','weekly','test','resumed')
              AND event_time>=@from AND event_time<@to AND @job IS NULL AND @portal IS NULL
            UNION ALL
            SELECT cadence||'-'||to_char(last_end AT TIME ZONE 'UTC','YYYYMMDD'),cadence,last_end,
                   NULL,NULL,NULL,NULL,NULL,NULL,last_end,delivered,'delivery'
            FROM keepwarm_digests d
            WHERE last_end>=@from AND last_end<@to AND @job IS NULL AND @portal IS NULL
              AND NOT EXISTS (SELECT FROM keepwarm_receipts r WHERE r.kind=d.cadence AND r.event_time=d.last_end)
        ), page AS (
            SELECT *,count(*) OVER () AS total,count(*) FILTER (WHERE kind='opened') OVER () AS openings,
                   count(*) FILTER (WHERE kind='recovered') OVER () AS recoveries
            FROM events ORDER BY event_time DESC,delivery_key DESC LIMIT @limit
        )
        SELECT e.*,o.event_id AS opening,f.event_id AS failure,s.event_id AS recovery,
               coalesce(r.channel,CASE WHEN e.attempted IS NULL THEN 'outbox' ELSE 'combined' END) AS channel,
               coalesce(r.outcome,CASE WHEN e.delivered THEN 'accepted'
                    WHEN e.attempted IS NOT NULL THEN 'unknown'
                    WHEN e.state IN ('superseded','removed') THEN 'suppressed' ELSE 'pending' END) AS outcome,
               coalesce(r.attempted,e.attempted) AS reserved,r.completed
        FROM page e CROSS JOIN policy p
        LEFT JOIN keepwarm_metrics o ON o.event_id=e.opening_id AND o.event_time>=p.floor_at
        LEFT JOIN keepwarm_metrics f ON f.event_id=e.last_failure_id AND f.event_time>=p.floor_at
        LEFT JOIN keepwarm_metrics s ON s.event_id=e.recovery_id AND s.event_time>=p.floor_at
        LEFT JOIN keepwarm_receipts r ON r.delivery_key=e.delivery_key AND r.event_time>=p.floor_at
        ORDER BY e.event_time DESC,e.delivery_key DESC,r.channel
        """;
}
