using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;
using Microsoft.Extensions.Options;
using Npgsql;

namespace KeepWarm.Persistence;

/// <summary>
/// PostgreSQL connection settings owned by the deployment.
/// </summary>
public sealed class Database
{
    /// <summary>
    /// Connection string for the dedicated catalogue.
    /// </summary>
    public string ConnectionString { get; set; } = "";
}
