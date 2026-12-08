using Inventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace Inventory.UnitTests.Infrastructure;

public sealed class SqliteConnectionStringsTests
{
    private static readonly string DatabaseFile = Path.Combine(Path.GetTempPath(), "inventory.db");

    [Fact]
    public void Runtime_connection_never_creates_the_database_file()
    {
        var builder = new SqliteConnectionStringBuilder(SqliteConnectionStrings.ForRuntime(DatabaseFile));

        Assert.Equal(SqliteOpenMode.ReadWrite, builder.Mode);
        Assert.Equal(DatabaseFile, builder.DataSource);
        Assert.True(builder.ForeignKeys);
    }

    [Fact]
    public void Migration_tool_connection_may_create_the_database_file()
    {
        var builder = new SqliteConnectionStringBuilder(SqliteConnectionStrings.ForMigrationTool(DatabaseFile));

        Assert.Equal(SqliteOpenMode.ReadWriteCreate, builder.Mode);
        Assert.True(builder.ForeignKeys);
    }

    [Fact]
    public void Pragmas_cover_the_mandatory_settings()
    {
        var text = SqlitePragmaInterceptor.PragmaCommandText;

        Assert.Contains("foreign_keys = ON", text, StringComparison.Ordinal);
        Assert.Contains("journal_mode = WAL", text, StringComparison.Ordinal);
        Assert.Contains("synchronous = FULL", text, StringComparison.Ordinal);
        Assert.Contains("busy_timeout = 5000", text, StringComparison.Ordinal);
    }
}
