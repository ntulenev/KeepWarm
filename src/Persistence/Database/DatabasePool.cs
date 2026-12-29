using Microsoft.Extensions.Options;

using Npgsql;

namespace KeepWarm.Persistence;

/// <summary>
/// Owns exactly one PostgreSQL connection pool per application host.
/// </summary>
public sealed class DatabasePool : IDatabasePool, IAsyncDisposable
{
    /// <summary>
    /// Initializes the shared pool from startup-validated settings.
    /// </summary>
    /// <param name="options">
    /// Configured PostgreSQL connection.
    /// </param>
    public DatabasePool(IOptions<Database> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        DataSource = NpgsqlDataSource.Create(options.Value.ConnectionString);
    }

    /// <summary>
    /// Connection source shared by the persistence adapters.
    /// </summary>
    public NpgsqlDataSource DataSource { get; }

    /// <inheritdoc/>
    public ValueTask DisposeAsync() => DataSource.DisposeAsync();
}
