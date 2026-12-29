using KeepWarm.Persistence;

using Microsoft.Extensions.Options;

using Npgsql;

namespace KeepWarm.Tests;

internal static class LocalDatabase
{
    internal static bool Installed =>
        int.TryParse(Environment.GetEnvironmentVariable("KEEPWARM_TEST_PORT"), out _) &&
        !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("KEEPWARM_TEST_SECRET"));

    internal static async Task<DatabasePool> CreatePoolAsync()
    {
        var port = int.Parse(Environment.GetEnvironmentVariable("KEEPWARM_TEST_PORT")!,
            System.Globalization.CultureInfo.InvariantCulture);
        var schema = "fixture_" + Guid.NewGuid().ToString("N");
        var settings = new NpgsqlConnectionStringBuilder
        {
            Host = "127.0.0.1",
            Port = port,
            Database = "postgres",
            Username = "testuser",
            Password = Environment.GetEnvironmentVariable("KEEPWARM_TEST_SECRET"),
            Pooling = false
        };
        await using var connection = new NpgsqlConnection(settings.ConnectionString);
        await connection.OpenAsync();
        await using var create = new NpgsqlCommand("CREATE SCHEMA " + schema, connection);
        _ = await create.ExecuteNonQueryAsync();
        settings.Pooling = true;
        settings.SearchPath = schema;
        return new(Options.Create(new Database { ConnectionString = settings.ConnectionString }));
    }
}
