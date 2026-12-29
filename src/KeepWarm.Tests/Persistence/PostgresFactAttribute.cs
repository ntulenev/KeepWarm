using Xunit;

namespace KeepWarm.Tests;

public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (!LocalDatabase.Installed)
        {
            Skip = "Run node tests/e2e/coverage.js for the isolated PostgreSQL suite.";
        }
    }
}
