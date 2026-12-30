using System.Collections.Immutable;

using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;

using NpgsqlTypes;

namespace KeepWarm.Persistence;

/// <summary>
/// Persists a shared scheduler observation with its interruption in one statement.
/// </summary>
/// <param name="pool">
/// Shared database connections.
/// </param>
public sealed class MonitoringStore(IDatabasePool pool) : IMonitoringStore
{
    /// <inheritdoc/>
    public async Task<MonitoringLog?> LoadAsync(DateTimeOffset cutoff, CancellationToken token)
    {
        await using var query = pool.DataSource.CreateCommand("""
            SELECT since,observed,stopped,started,resumed,estimated
            FROM keepwarm_checkpoint LEFT JOIN keepwarm_interruptions ON resumed>@cutoff
            ORDER BY resumed
            """);
        _ = query.Parameters.AddWithValue("cutoff", cutoff.UtcDateTime);
        await using var reader = await query.ExecuteReaderAsync(token);
        if (!await reader.ReadAsync(token))
        {
            return null;
        }
        var since = (DateTime)reader["since"];
        var observed = (DateTime)reader["observed"];
        var stopped = (bool)reader["stopped"];
        var gaps = ImmutableArray.CreateBuilder<MonitoringGap>();
        do
        {
            if (reader["started"] is DateTime start)
            {
                gaps.Add(new(start, (DateTime)reader["resumed"], (bool)reader["estimated"]));
            }
        }
        while (await reader.ReadAsync(token));
        return new(since, observed, stopped, gaps.ToImmutable());
    }

    /// <inheritdoc/>
    public async Task<bool> SaveAsync(MonitoringLog snapshot, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        await using var query = pool.DataSource.CreateCommand("""
            WITH advanced AS (
                INSERT INTO keepwarm_checkpoint(since,observed,stopped)
                VALUES (@since,@observed,@stopped)
                ON CONFLICT (singleton) DO UPDATE SET
                    observed=excluded.observed,stopped=excluded.stopped
                WHERE keepwarm_checkpoint.observed < excluded.observed
                RETURNING observed
            ), recorded AS (
                INSERT INTO keepwarm_interruptions(started,resumed,estimated)
                SELECT @start,observed,@estimate FROM advanced WHERE @start IS NOT NULL
                ON CONFLICT DO NOTHING
            )
            SELECT EXISTS (SELECT FROM advanced)
            """);
        _ = query.Parameters.AddWithValue("since", snapshot.Since.UtcDateTime);
        _ = query.Parameters.AddWithValue("observed", snapshot.Observed.UtcDateTime);
        _ = query.Parameters.AddWithValue("stopped", snapshot.Stopped);
        _ = query.Parameters.AddWithValue("start", NpgsqlDbType.TimestampTz,
            (object?)snapshot.Resumed?.From.UtcDateTime ?? DBNull.Value);
        _ = query.Parameters.AddWithValue("estimate", snapshot.Resumed?.Estimated == true);
        return await query.ExecuteScalarAsync(token) is true;
    }
}
