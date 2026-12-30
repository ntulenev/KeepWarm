using System.Collections.Immutable;

using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;

namespace KeepWarm.Persistence;

/// <summary>
/// Keeps missed-check suppression durable across restarts.
/// </summary>
/// <param name="pool">
/// Shared database connection pool.
/// </param>
public sealed class MissedAlertsStore(IDatabasePool pool) : IMissedAlertsStore
{
    /// <inheritdoc/>
    public async Task<bool> EnabledAsync(CancellationToken token)
    {
        await using var query = pool.DataSource.CreateCommand("SELECT notify_missed FROM keepwarm_settings");
        return await query.ExecuteScalarAsync(token) is true;
    }

    /// <inheritdoc/>
    public async Task<ImmutableArray<JobId>> ClaimAsync(DeliveryEvent item, PortalName portal,
        IReadOnlyList<RunId> events, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(item);
        await using var query = pool.DataSource.CreateCommand("""
            WITH claimed AS (
                UPDATE keepwarm_jobs j SET missed_through=m.due
                FROM keepwarm_metrics m CROSS JOIN keepwarm_settings s
                WHERE s.notify_missed AND j.id=m.job_id AND j.enabled AND j.missed_through IS NULL
                  AND m.event_id=ANY(@events) AND m.revision>=j.cadence_revision AND m.portal=@portal
                  AND m.due IS NOT NULL AND m.outcome='skipped' AND m.reason<>'maintenance'
                  AND m.event_time>=greatest(s.history_floor,now()-s.metrics_retention_days*interval '24 hours')
                  AND NOT EXISTS (SELECT FROM keepwarm_maintenance w WHERE w.portal=m.portal
                      AND w.starts<=now() AND w.ends>now())
                  AND NOT EXISTS (SELECT FROM keepwarm_metrics x WHERE x.job_id=j.id AND x.due>m.due
                      AND x.revision>=j.cadence_revision AND (x.outcome<>'skipped' OR x.reason='maintenance'))
                RETURNING j.id
            )
            INSERT INTO keepwarm_missed_batches(delivery_key,event_time,portal,job_ids)
            SELECT @key,@time,@portal,array_agg(id ORDER BY id) FROM claimed HAVING count(*)>0
            RETURNING job_ids
            """);
        ArgumentNullException.ThrowIfNull(events);
        _ = query.Parameters.AddWithValue("events", events.Select(id => id.Value).ToArray());
        _ = query.Parameters.AddWithValue("key", item.Key.Value);
        _ = query.Parameters.AddWithValue("time", item.Time);
        _ = query.Parameters.AddWithValue("portal", portal.Value);
        var claimed = await query.ExecuteScalarAsync(token) as Guid[] ?? [];
        return [.. claimed.Select(id => new JobId(id))];
    }
}
