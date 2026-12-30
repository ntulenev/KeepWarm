using KeepWarm.Models;

using Npgsql;

namespace KeepWarm.Persistence;

/// <summary>
/// Reads bounded per-job evidence as part of the existing private report batch.
/// </summary>
internal static class RiskReader
{
    /// <summary>
    /// Attaches one bounded sample to the first mark for each visible job.
    /// </summary>
    /// <param name="activity">
    /// Internal activity query with parameterized filters.
    /// </param>
    internal static string Include(string activity) => $"""
        WITH risk AS MATERIALIZED ({_query}),
        ranked AS (
            SELECT a.*,row_number() OVER (
                PARTITION BY schedule_id ORDER BY event_time DESC,event_id DESC
            ) AS position
            FROM ({activity}) a
        )
        SELECT ranked.*,risk.* FROM ranked
        LEFT JOIN risk ON ranked.schedule_id=risk.id AND ranked.position=1
        ORDER BY ranked.event_time DESC,ranked.event_id DESC
        """;

    /// <summary>
    /// Reads the first mark or the placeholder row for a job with no marks.
    /// </summary>
    /// <param name="row">
    /// Current private activity row.
    /// </param>
    internal static RiskEvidence Read(NpgsqlDataReader row)
    {
        var policy = new RiskPolicy(new((long)row["risk_revision"]),
            (int)row["warning_days"], (int)row["critical_days"], (int)row["slow_checks"]);
        return new(new((long)row["health_revision"]), policy,
            row["observed"] is DateTime observed ? observed : null,
            row["expiry"] is DateTime expires ? expires : null,
            [.. row.GetFieldValue<long?[]>(row.GetOrdinal("samples"))]);
    }

    private static readonly string _query = $"""
        SELECT j.id,j.health_revision,s.risk_revision,s.warning_days,s.critical_days,s.slow_checks,
               cert.event_time AS observed,cert.certificate_expires AS expiry,
               ARRAY(
                  SELECT CASE WHEN outcome='success' AND retries=0 AND NOT coalesce(in_maintenance,false)
                              THEN duration_ms END
                  FROM keepwarm_metrics WHERE job_id=j.id AND revision>=j.health_revision
                      AND due IS NOT NULL AND event_time>=@cutoff
                  ORDER BY due DESC,event_id DESC LIMIT {LatencyTrend.LIMIT}
               ) AS samples
        FROM keepwarm_jobs j CROSS JOIN keepwarm_settings s
        LEFT JOIN LATERAL (
            SELECT event_time,certificate_expires FROM keepwarm_metrics
            WHERE job_id=j.id AND revision>=j.health_revision AND event_time>=@cutoff
                AND certificate_expires IS NOT NULL
            ORDER BY event_time DESC,event_id DESC LIMIT 1
        ) cert ON true
        WHERE j.id=ANY(@ids)
        """;
}
