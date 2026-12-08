using Microsoft.Data.Sqlite;

namespace Inventory.Infrastructure.Persistence;

/// <summary>
/// Builds SQLite connection strings for the single application database (ADR-04).
/// </summary>
internal static class SqliteConnectionStrings
{
    /// <summary>
    /// Connection string used by the running application. The database file must already
    /// exist: creating and migrating it is an explicit installer step (ADR-16), so the
    /// host never silently creates an empty database.
    /// </summary>
    public static string ForRuntime(string databaseFile) => Build(databaseFile, SqliteOpenMode.ReadWrite);

    /// <summary>
    /// Connection string used by the migration tooling, which is allowed to create the file.
    /// </summary>
    public static string ForMigrationTool(string databaseFile) => Build(databaseFile, SqliteOpenMode.ReadWriteCreate);

    private static string Build(string databaseFile, SqliteOpenMode mode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseFile);

        return new SqliteConnectionStringBuilder
        {
            DataSource = databaseFile,
            Mode = mode,
            Cache = SqliteCacheMode.Private,
            ForeignKeys = true,
            Pooling = true,
            DefaultTimeout = 30,
        }.ToString();
    }
}
