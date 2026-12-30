using System.Collections.Immutable;

using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;

using Npgsql;

namespace KeepWarm.Persistence;

/// <summary>
/// Stores job definitions and their audit records in PostgreSQL.
/// </summary>
public sealed class Postgres : IStorage
{
    /// <summary>
    /// Uses the connection pool owned by the host.
    /// </summary>
    /// <param name="pool">
    /// Shared, validated PostgreSQL data source.
    /// </param>
    public Postgres(IDatabasePool pool)
    {
        ArgumentNullException.ThrowIfNull(pool);
        _pool = pool.DataSource;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Definition>> LoadAsync(CancellationToken token)
    {
        await using var connection = await _pool.OpenConnectionAsync(token);
        await using var transaction = await connection.BeginTransactionAsync(token);
        var assembly = typeof(Postgres).Assembly;
        foreach (var name in assembly.GetManifestResourceNames()
            .Where(n => n.EndsWith(".sql", StringComparison.Ordinal)).Order())
        {
            using var sql = new StreamReader(assembly.GetManifestResourceStream(name)!);
            await using var migration = connection.CreateCommand();
            migration.CommandText = await sql.ReadToEndAsync(token);
            _ = await migration.ExecuteNonQueryAsync(token);
        }
        await transaction.CommitAsync(token);

        await using var query = connection.CreateCommand();
        query.CommandText = "SELECT * FROM keepwarm_jobs ORDER BY id";
        await using var reader = await query.ExecuteReaderAsync(token);
        var jobs = ImmutableArray.CreateBuilder<Definition>();
        while (await reader.ReadAsync(token))
        {
            jobs.Add(new(new((Guid)reader["id"]), new((long)reader["revision"]),
                new(new((string)reader["name"]), new((string)reader["description"]),
                    new((string)reader["url"]), new((int)reader["interval_seconds"]),
                    new((int)reader["timeout_seconds"]), (bool)reader["enabled"],
                    new((string)reader["method"], reader["body"] as string,
                        reader["content_type"] as string), new((string)reader["portal"]),
                    new(reader["expected_code"] as int?, reader["contains_text"] as string,
                        reader["json_path"] as string, reader["json_value"] as string,
                        reader["slow_ms"] as int?, (int)reader["retries"])))
            {
                HealthSince = new((long)reader["health_revision"]),
                CadenceSince = new((long)reader["cadence_revision"]),
                FirstExpected = reader["first_expected"] is DateTime first ? first : null,
                SavedDue = reader["next_due"] is DateTime due ? due : null
            });
        }
        return jobs.ToImmutable();
    }

    /// <inheritdoc/>
    public async Task<bool> CommitAsync(Definition? before, Definition? after,
        AuditActor actor, AuditAction action,
        CancellationToken token)
    {
        await using var command = _pool.CreateCommand();
        return await CommitAsync(command, before, after, actor, action, token);
    }

    /// <inheritdoc/>
    public async Task<bool> ImportAsync(IReadOnlyList<Definition> jobs, AuditActor actor, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(jobs);
        await using var connection = await _pool.OpenConnectionAsync(token);
        await using var transaction = await connection.BeginTransactionAsync(token);
        foreach (var job in jobs)
        {
            await using var command = connection.CreateCommand();
            if (job.Spec.Enabled || !await CommitAsync(command, null, job, actor, new("import"), token))
            {
                return false;
            }
        }

        await transaction.CommitAsync(token);
        return true;
    }

    private static async Task<bool> CommitAsync(NpgsqlCommand command, Definition? before, Definition? after,
        AuditActor actor, AuditAction action, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(action);
        _ = command.Parameters.AddWithValue("id", (before ?? after ?? throw new ArgumentNullException(nameof(after))).Id.Value);
        if (before != null)
        {
            _ = command.Parameters.AddWithValue("expected", before.Revision.Value);
        }

        if (after != null)
        {
            _ = command.Parameters.AddWithValue("revision", after.Revision.Value);
            _ = command.Parameters.AddWithValue("cadence", after.CadenceSince.Value);
            _ = command.Parameters.AddWithValue("first", NpgsqlTypes.NpgsqlDbType.TimestampTz,
                (object?)after.FirstExpected ?? DBNull.Value);
            if (before != null)
            {
                _ = command.Parameters.AddWithValue("reset", !after.ContinuesHealth(before));
            }

            _ = command.Parameters.AddWithValue("name", after.Spec.Name.Value);
            _ = command.Parameters.AddWithValue("description", after.Spec.Description.Value);
            _ = command.Parameters.AddWithValue("url", after.Spec.Target.Address.OriginalString);
            _ = command.Parameters.AddWithValue("interval", after.Spec.Interval.Seconds);
            _ = command.Parameters.AddWithValue("timeout", after.Spec.Timeout.Seconds);
            _ = command.Parameters.AddWithValue("portal", after.Spec.Portal.Value);
            var checks = after.Spec.Checks;
            _ = command.Parameters.AddWithValue("status", (object?)checks.ExpectedCode?.Value ?? DBNull.Value);
            _ = command.Parameters.AddWithValue("contains", (object?)checks.Contains ?? DBNull.Value);
            _ = command.Parameters.AddWithValue("path", (object?)checks.JsonPath ?? DBNull.Value);
            _ = command.Parameters.AddWithValue("value", (object?)checks.JsonValue ?? DBNull.Value);
            _ = command.Parameters.AddWithValue("slow", (object?)checks.SlowMs ?? DBNull.Value);
            _ = command.Parameters.AddWithValue("retries", checks.Retries);
            var payload = after.Spec.Payload;
            _ = command.Parameters.AddWithValue("method", payload.Method.Value);
            _ = command.Parameters.AddWithValue("body", (object?)payload.Body ?? DBNull.Value);
            _ = command.Parameters.AddWithValue("type",
                (object?)payload.ContentType ?? DBNull.Value);
            _ = command.Parameters.AddWithValue("enabled", after.Spec.Enabled);
        }
        var mutation = after == null ? DELETE : before == null ? INSERT : UPDATE;
        _ = command.Parameters.AddWithValue("actor", actor.Value);
        _ = command.Parameters.AddWithValue("action", action.Value);
        command.CommandText = $"""
            WITH changed AS ({mutation} RETURNING id,revision)
            INSERT INTO keepwarm_changes(actor,action,job_id,revision)
                SELECT @actor,@action,id,revision FROM changed
            """;
        try
        { return await command.ExecuteNonQueryAsync(token) == 1; }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return false;
        }
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<AuditEntry>> ChangesAsync(AuditSequence? before,
        CancellationToken token)
    {
        await using var query = _pool.CreateCommand("""
            SELECT sequence, changed, actor, action, job_id, revision, detail
            FROM keepwarm_changes CROSS JOIN keepwarm_settings WHERE sequence<@before
                AND changed>=greatest(history_floor, now()-metrics_retention_days*interval '24 hours')
            ORDER BY sequence DESC LIMIT 100
            """);
        _ = query.Parameters.AddWithValue("before", before?.Value ?? long.MaxValue);
        await using var reader = await query.ExecuteReaderAsync(token);
        var changes = ImmutableArray.CreateBuilder<AuditEntry>();
        while (await reader.ReadAsync(token))
        {
            changes.Add(new(new((long)reader["sequence"]), new((DateTime)reader["changed"]),
                new((string)reader["actor"]), new((string)reader["action"]),
                reader["job_id"] is Guid id ? new JobId(id) : null,
                reader["revision"] is long version ? new Revision(version) : null, reader["detail"] as string));
        }

        return changes.ToImmutable();
    }

    private const string INSERT = """
        INSERT INTO keepwarm_jobs
          (id, revision, health_revision, name, description, url, interval_seconds, timeout_seconds, enabled,
           method, body, content_type, portal, expected_code, contains_text, json_path, json_value, slow_ms, retries,
           cadence_revision, first_expected)
        VALUES (@id, @revision, @revision, @name, @description, @url, @interval, @timeout, @enabled,
                @method, @body, @type, @portal, @status, @contains, @path, @value, @slow, @retries, @cadence, @first)
        """;
    private const string UPDATE = """
        UPDATE keepwarm_jobs SET revision=@revision, name=@name, description=@description,
            url=@url, interval_seconds=@interval, timeout_seconds=@timeout, enabled=@enabled,
            portal=@portal, method=@method, body=@body, content_type=@type,
            expected_code=@status, contains_text=@contains, json_path=@path, json_value=@value,
            slow_ms=@slow, retries=@retries, cadence_revision=@cadence, first_expected=@first,
            next_due=CASE WHEN cadence_revision=@cadence AND @enabled THEN next_due END,
            missed_through=CASE WHEN cadence_revision=@cadence AND @enabled THEN missed_through END,
            health_revision=CASE WHEN @reset THEN @revision ELSE health_revision END
        WHERE id=@id AND revision=@expected
        """;
    private const string DELETE =
        "DELETE FROM keepwarm_jobs WHERE id=@id AND revision=@expected";
    private readonly NpgsqlDataSource _pool;
}
