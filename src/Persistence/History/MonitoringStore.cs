using System.Collections.Immutable;
using System.Text.Json;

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
            SELECT since,observed,stopped,started,resumed,estimated,cause,schedules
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
                var cause = GapCause.Restore(reader["cause"] as string,
                    (bool)reader["estimated"]);
                gaps.Add(new(start, (DateTime)reader["resumed"], cause,
                    ReadSchedules(reader["schedules"] as string)));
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
                INSERT INTO keepwarm_interruptions(started,resumed,estimated,cause,schedules)
                SELECT @start,observed,@estimate,@cause,@schedules
                FROM advanced WHERE @start IS NOT NULL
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
        _ = query.Parameters.AddWithValue("cause", NpgsqlDbType.Text,
            (object?)snapshot.Resumed?.Cause.Value ?? DBNull.Value);
        _ = query.Parameters.AddWithValue("schedules", NpgsqlDbType.Jsonb,
            snapshot.Resumed?.Schedules is { } rows ?
            JsonSerializer.Serialize(rows.Select(r => new
            {
                job = r.Job.Value,
                name = r.Name.Value,
                portal = r.Portal.Value,
                first = r.First,
                interval = r.Interval.Seconds,
                count = r.Count
            })) : DBNull.Value);
        return await query.ExecuteScalarAsync(token) is true;
    }

    private static ImmutableArray<GapSchedule>? ReadSchedules(string? json)
    {
        if (json == null)
        {
            return null;
        }
        using var rows = JsonDocument.Parse(json);
        return [.. rows.RootElement.EnumerateArray().Select(r => new GapSchedule(
            new(r.GetProperty("job").GetGuid()),
            new(r.GetProperty("name").GetString()),
            new(r.GetProperty("portal").GetString()),
            r.GetProperty("first").GetDateTimeOffset(),
            new(r.GetProperty("interval").GetInt32()),
            r.GetProperty("count").GetInt32()))];
    }
}
