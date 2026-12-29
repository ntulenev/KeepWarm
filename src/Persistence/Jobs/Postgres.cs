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
            await migration.ExecuteNonQueryAsync(token);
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
                    new((int)reader["timeout_seconds"]), (bool)reader["enabled"])));
        }
        return jobs;
    }

    /// <inheritdoc/>
    public async Task<bool> CommitAsync(Definition? before, Definition? after,
        CancellationToken token)
    {
        await using var command = _pool.CreateCommand();
        command.Parameters.AddWithValue("id", (before ?? after ?? throw new ArgumentNullException(nameof(after))).Id.Value);
        if (before != null)
            command.Parameters.AddWithValue("expected", before.Revision.Value);
        if (after != null)
        {
            command.Parameters.AddWithValue("revision", after.Revision.Value);
            command.Parameters.AddWithValue("name", after.Spec.Name.Value);
            command.Parameters.AddWithValue("description", after.Spec.Description.Value);
            command.Parameters.AddWithValue("url", after.Spec.Target.Address.OriginalString);
            command.Parameters.AddWithValue("interval", after.Spec.Interval.Seconds);
            command.Parameters.AddWithValue("timeout", after.Spec.Timeout.Seconds);
            command.Parameters.AddWithValue("enabled", after.Spec.Enabled);
        }
        command.CommandText = after == null ? DELETE : before == null ? INSERT : UPDATE;
        try { return await command.ExecuteNonQueryAsync(token) == 1; }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return false;
        }
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync() => _pool.DisposeAsync();

    private const string INSERT = """
        INSERT INTO keepwarm_jobs
          (id, revision, name, description, url, interval_seconds, timeout_seconds, enabled)
        VALUES (@id, @revision, @name, @description, @url, @interval, @timeout, @enabled)
        """;
    private const string UPDATE = """
        UPDATE keepwarm_jobs SET revision=@revision, name=@name, description=@description,
            url=@url, interval_seconds=@interval, timeout_seconds=@timeout, enabled=@enabled
        WHERE id=@id AND revision=@expected
        """;
    private const string DELETE =
        "DELETE FROM keepwarm_jobs WHERE id=@id AND revision=@expected";
    private readonly NpgsqlDataSource _pool;
}
