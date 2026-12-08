using Microsoft.Data.Sqlite;

namespace Inventory.IntegrationTests.Infrastructure;

/// <summary>
/// A throw-away directory for one test, optionally holding an (empty) SQLite database file.
/// Real SQLite files are used, never an in-memory provider (ADR-17).
/// </summary>
internal sealed class TemporaryDatabase : IDisposable
{
    private TemporaryDatabase(bool create)
    {
        Directory = Path.Combine(Path.GetTempPath(), "inventory-tests", Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(Directory);
        FilePath = Path.Combine(Directory, "inventory.db");

        if (create)
        {
            using var connection = new SqliteConnection(
                new SqliteConnectionStringBuilder { DataSource = FilePath, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false }.ToString());
            connection.Open();
        }
    }

    public string Directory { get; }

    public string FilePath { get; }

    /// <summary>Creates an empty database file, as the installer step would (ADR-16).</summary>
    public static TemporaryDatabase CreateExisting() => new(create: true);

    /// <summary>Reserves a path but leaves the database file absent.</summary>
    public static TemporaryDatabase CreateMissing() => new(create: false);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try
        {
            System.IO.Directory.Delete(Directory, recursive: true);
        }
        catch (IOException)
        {
            // Best effort: a file still held open must not fail the test run.
        }
    }
}
