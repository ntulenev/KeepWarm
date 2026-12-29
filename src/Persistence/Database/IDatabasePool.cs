using Npgsql;

namespace KeepWarm.Persistence;

/// <summary>
/// Supplies a single PostgreSQL data source to persistence adapters.
/// </summary>
public interface IDatabasePool
{
    /// <summary>
    /// Connection source owned by the host.
    /// </summary>
    NpgsqlDataSource DataSource { get; }
}
