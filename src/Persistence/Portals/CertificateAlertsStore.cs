using System.Collections.Immutable;

using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;

namespace KeepWarm.Persistence;

/// <summary>
/// Reads the latest retained expiry per job and reserves reminders before sending.
/// </summary>
/// <param name="pool">
/// Shared PostgreSQL connections.
/// </param>
public sealed class CertificateAlertsStore(IDatabasePool pool) : ICertificateAlertsStore
{
    /// <inheritdoc/>
    public async Task<ImmutableArray<CertificateAlert>> DueAsync(Snapshot state, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(state);
        var jobs = state.Jobs.Select(view => view.Job)
            .Where(job => job.Spec.Enabled && !state.Suppressed(job.Spec.Portal, state.Now))
            .ToDictionary(job => job.Id.Value);
        if (jobs.Count == 0)
        {
            return [];
        }

        await using var query = pool.DataSource.CreateCommand(READ);
        _ = query.Parameters.AddWithValue("ids", jobs.Keys.ToArray());
        var due = ImmutableArray.CreateBuilder<CertificateAlert>();
        await using var row = await query.ExecuteReaderAsync(token);
        while (await row.ReadAsync(token))
        {
            var job = jobs[(Guid)row["id"]];
            if (job.Revision.Value != (long)row["revision"])
            {
                continue;
            }

            var policy = new RiskPolicy(new((long)row["risk_revision"]), (int)row["warning_days"],
                (int)row["critical_days"], (int)row["slow_checks"]);
            var prior = row["kind"] is string kind ? new DeliveryKind(kind) : null;
            var alert = CertificateAlert.Evaluate(job, policy, (DateTime)row["expires"], state.Now, prior);
            if (alert != null)
            {
                due.Add(alert);
            }
        }

        return due.ToImmutable();
    }

    /// <inheritdoc/>
    public async Task<bool> ClaimAsync(CertificateAlert alert, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(alert);
        await using var query = pool.DataSource.CreateCommand(CLAIM);
        _ = query.Parameters.AddWithValue("id", alert.Job.Value);
        _ = query.Parameters.AddWithValue("version", alert.Version.Value);
        _ = query.Parameters.AddWithValue("policy", alert.Policy.Value);
        _ = query.Parameters.AddWithValue("expires", alert.Expires);
        _ = query.Parameters.AddWithValue("kind", alert.Item.Kind.Value);
        _ = query.Parameters.AddWithValue("key", alert.Item.Key.Value);
        _ = query.Parameters.AddWithValue("time", alert.Item.Time);
        return await query.ExecuteNonQueryAsync(token) == 1;
    }

    private const string LATEST = """
        FROM keepwarm_settings s JOIN keepwarm_jobs j ON s.notify_certificates AND j.enabled
        JOIN LATERAL (
            SELECT m.certificate_expires AS expires
            FROM keepwarm_metrics m WHERE m.job_id=j.id AND m.revision>=j.health_revision
              AND m.certificate_expires IS NOT NULL
              AND m.event_time>=greatest(s.history_floor,now()-s.metrics_retention_days*interval '24 hours')
            ORDER BY m.event_time DESC,m.event_id DESC LIMIT 1
        ) cert ON true
        """;

    private const string READ = $"""
        SELECT j.id,j.revision,s.risk_revision,s.warning_days,s.critical_days,s.slow_checks,cert.expires,c.kind
        {LATEST}
        LEFT JOIN keepwarm_tls_claims c ON c.job_id=j.id AND c.health_revision=j.health_revision
            AND c.expires=cert.expires
        WHERE j.id=ANY(@ids)
        """;

    private const string CLAIM = $"""
        WITH candidate AS (
            SELECT j.id,j.name,j.portal,j.health_revision
            {LATEST}
            WHERE j.id=@id AND j.revision=@version AND s.risk_revision=@policy AND cert.expires=@expires
            FOR SHARE OF j,s
        ), claimed AS (
            INSERT INTO keepwarm_tls_claims(job_id,health_revision,expires,kind)
            SELECT id,health_revision,@expires,@kind FROM candidate
            ON CONFLICT (job_id,health_revision,expires) DO UPDATE SET kind=excluded.kind
                WHERE keepwarm_tls_claims.kind='tls_warning' AND excluded.kind='tls_urgent'
            RETURNING job_id
        )
        INSERT INTO keepwarm_tls_events(delivery_key,kind,event_time,job_id,name,portal)
        SELECT @key,@kind,@time,id,name,portal FROM candidate JOIN claimed ON job_id=id
        """;
}
