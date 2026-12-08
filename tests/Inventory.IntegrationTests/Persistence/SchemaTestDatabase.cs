using Inventory.Infrastructure.Persistence;
using Inventory.IntegrationTests.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Persistence;

/// <summary>
/// A throw-away SQLite file whose tables are created from the current EF model, opened with
/// the same connection string and pragmas as the running application. Test-only: production
/// databases are created by migrations (ADR-16), which are not generated yet.
/// </summary>
internal sealed class SchemaTestDatabase : IDisposable
{
    private readonly TemporaryDatabase _file;
    private readonly DbContextOptions<InventoryDbContext> _options;

    private SchemaTestDatabase(TemporaryDatabase file)
    {
        _file = file;
        _options = new DbContextOptionsBuilder<InventoryDbContext>()
            .UseSqlite(SqliteConnectionStrings.ForRuntime(file.FilePath))
            .AddInterceptors(new SqlitePragmaInterceptor())
            .Options;
    }

    public static async Task<SchemaTestDatabase> CreateAsync(CancellationToken cancellationToken)
    {
        var database = new SchemaTestDatabase(TemporaryDatabase.CreateExisting());
        await using var context = database.NewContext();
        await context.Database.EnsureCreatedAsync(cancellationToken);
        return database;
    }

    /// <summary>A fresh context (empty change tracker), as a new request would get.</summary>
    public InventoryDbContext NewContext() => new(_options);

    /// <summary>Runs a query and returns every row as name/value pairs.</summary>
    public async Task<List<Dictionary<string, object?>>> QueryAsync(string sql, CancellationToken cancellationToken)
    {
        await using var context = NewContext();
        await context.Database.OpenConnectionAsync(cancellationToken);
        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = sql;

        var rows = new List<Dictionary<string, object?>>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var row = new Dictionary<string, object?>(StringComparer.Ordinal);
            for (var i = 0; i < reader.FieldCount; i++)
            {
                row[reader.GetName(i)] = await reader.IsDBNullAsync(i, cancellationToken) ? null : reader.GetValue(i);
            }

            rows.Add(row);
        }

        return rows;
    }

    /// <summary>Executes raw SQL, bypassing the EF model (used to prove database-level constraints).</summary>
    public async Task ExecuteAsync(string sql, CancellationToken cancellationToken)
    {
        await using var context = NewContext();
        await context.Database.ExecuteSqlRawAsync(sql, cancellationToken);
    }

    public void Dispose() => _file.Dispose();
}

internal static class SqliteConstraint
{
    public const int Check = 275;       // SQLITE_CONSTRAINT_CHECK
    public const int ForeignKey = 787;  // SQLITE_CONSTRAINT_FOREIGNKEY

    // SQLITE_CONSTRAINT_TRIGGER: SQLite enforces ON DELETE/UPDATE RESTRICT through an internal
    // trigger, so a RESTRICT violation carries this code (message "FOREIGN KEY constraint failed").
    public const int ForeignKeyRestrict = 1811;
    public const int NotNull = 1299;    // SQLITE_CONSTRAINT_NOTNULL
    public const int Unique = 2067;     // SQLITE_CONSTRAINT_UNIQUE

    /// <summary>Asserts that <paramref name="exception"/> is (or wraps) a SQLite constraint violation of the given kind.</summary>
    public static void AssertViolation(Exception exception, int extendedCode)
    {
        var sqlite = exception as SqliteException ?? exception.InnerException as SqliteException;
        Assert.NotNull(sqlite);
        Assert.Equal(extendedCode, sqlite.SqliteExtendedErrorCode);
    }
}
