using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;

using Microsoft.Extensions.Options;

using Npgsql;

namespace KeepWarm.Persistence;

/// <summary>
/// Stores only job configuration in PostgreSQL.
/// </summary>
public sealed class Postgres : IStorage, IAsyncDisposable
{
    /// <summary>
    /// Opens a dedicated connection pool.
    /// </summary>
    /// <param name="options">
    /// Validated database settings.
    /// </param>
    public Postgres(IOptions<Database> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _pool = NpgsqlDataSource.Create(options.Value.ConnectionString);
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
        var jobs = new List<Definition>();
        while (await reader.ReadAsync(token))
        {
            jobs.Add(new(new((Guid)reader["id"]), new((long)reader["revision"]),
                new(new((string)reader["name"]), new((string)reader["description"]),
                    new((string)reader["url"]), new((int)reader["interval_seconds"]),
                    new((int)reader["timeout_seconds"]), (bool)reader["enabled"],
                    new((string)reader["method"], reader["body"] as string,
                        reader["content_type"] as string), new((string)reader["portal"]))));
        }
        return jobs;
    }

    /// <inheritdoc/>
    public async Task<bool> CommitAsync(Definition? before, Definition? after,
        string actor, string action,
        CancellationToken token)
    {
        await using var command = _pool.CreateCommand();
        _ = command.Parameters.AddWithValue("id", (before ?? after ?? throw new ArgumentNullException(nameof(after))).Id.Value);
        if (before != null)
        {
            _ = command.Parameters.AddWithValue("expected", before.Revision.Value);
        }

        if (after != null)
        {
            _ = command.Parameters.AddWithValue("revision", after.Revision.Value);
            _ = command.Parameters.AddWithValue("name", after.Spec.Name.Value);
            _ = command.Parameters.AddWithValue("description", after.Spec.Description.Value);
            _ = command.Parameters.AddWithValue("url", after.Spec.Target.Address.OriginalString);
            _ = command.Parameters.AddWithValue("interval", after.Spec.Interval.Seconds);
            _ = command.Parameters.AddWithValue("timeout", after.Spec.Timeout.Seconds);
            _ = command.Parameters.AddWithValue("portal", after.Spec.Portal.Value);
            var payload = after.Spec.Payload;
            _ = command.Parameters.AddWithValue("method", payload.Method);
            _ = command.Parameters.AddWithValue("body", (object?)payload.Body ?? DBNull.Value);
            _ = command.Parameters.AddWithValue("type",
                (object?)payload.ContentType ?? DBNull.Value);
            _ = command.Parameters.AddWithValue("enabled", after.Spec.Enabled);
        }
        var mutation = after == null ? DELETE : before == null ? INSERT : UPDATE;
        _ = command.Parameters.AddWithValue("actor", actor);
        _ = command.Parameters.AddWithValue("action", action);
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
    public async Task<IReadOnlyList<AuditEntry>> ChangesAsync(long? before,
        CancellationToken token)
    {
        await using var query = _pool.CreateCommand("""
            SELECT sequence, changed, actor, action, job_id, revision
            FROM keepwarm_changes CROSS JOIN keepwarm_settings WHERE sequence<@before
                AND changed>=greatest(history_floor, now()-metrics_retention_days*interval '24 hours')
            ORDER BY sequence DESC LIMIT 100
            """);
        _ = query.Parameters.AddWithValue("before", before ?? long.MaxValue);
        await using var reader = await query.ExecuteReaderAsync(token);
        var changes = new List<AuditEntry>();
        while (await reader.ReadAsync(token))
        {
            changes.Add(new((long)reader["sequence"], new((DateTime)reader["changed"]),
                (string)reader["actor"], (string)reader["action"], new((Guid)reader["job_id"]),
                (long)reader["revision"]));
        }

        return changes;
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync() => _pool.DisposeAsync();

    private const string INSERT = """
        INSERT INTO keepwarm_jobs
          (id, revision, name, description, url, interval_seconds, timeout_seconds, enabled,
           method, body, content_type, portal)
        VALUES (@id, @revision, @name, @description, @url, @interval, @timeout, @enabled,
                @method, @body, @type, @portal)
        """;
    private const string UPDATE = """
        UPDATE keepwarm_jobs SET revision=@revision, name=@name, description=@description,
            url=@url, interval_seconds=@interval, timeout_seconds=@timeout, enabled=@enabled,
            portal=@portal, method=@method, body=@body, content_type=@type
        WHERE id=@id AND revision=@expected
        """;
    private const string DELETE =
        "DELETE FROM keepwarm_jobs WHERE id=@id AND revision=@expected";
    private readonly NpgsqlDataSource _pool;
}
