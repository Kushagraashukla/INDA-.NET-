using Inventory.Infrastructure.Persistence;
using Inventory.IntegrationTests.Application;
using Inventory.IntegrationTests.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Inventory.IntegrationTests.Persistence;

/// <summary>
/// W4 C-3, the independently safe part: a migration lock row left behind by an interrupted run is detected and reported before
/// anything is changed. The row is never cleared, no timeout exists, and no recovery procedure is built; those are owner decisions.
/// The "left behind" state is made by inserting the row EF Core writes (W4.28 observed the same row after a process kill); no
/// process is killed here. All databases are temporary files.
/// </summary>
public sealed class MigrationLockRecoveryTests
{
    private const string Previous = "20261217094046_ReturnRequest";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<InstallationHost> HostAtPreviousMigrationAsync(TemporaryDatabase folder)
    {
        var host = new InstallationHost(folder, allowCreate: false, applyMigrations: true);
        await host.QueryAsync(async db =>
        {
            await db.GetService<IMigrator>().MigrateAsync(Previous, Ct);
            return 0;
        });
        SqliteConnection.ClearAllPools();
        return host;
    }

    private static long Scalar(string file, string sql)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static void InsertLockRow(string file)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO \"__EFMigrationsLock\" (\"Id\", \"Timestamp\") VALUES (1, '2026-12-22T00:00:00.0000000+00:00');";
        command.ExecuteNonQuery();
    }

    [Fact]
    public void A_file_with_no_lock_table_or_an_empty_one_reports_no_lock()
    {
        using var folder = TemporaryDatabase.CreateExisting();
        Assert.Equal(MigrationLockState.NoLock, MigrationLockProbe.Inspect(folder.FilePath));

        using var missing = TemporaryDatabase.CreateMissing();
        Assert.Equal(MigrationLockState.NoLock, MigrationLockProbe.Inspect(missing.FilePath));
    }

    [Fact]
    public async Task A_left_over_row_with_nobody_holding_the_file_is_reported_and_nothing_is_changed()
    {
        using var folder = TemporaryDatabase.CreateExisting();
        using var host = await HostAtPreviousMigrationAsync(folder);
        Assert.Equal(MigrationLockState.NoLock, MigrationLockProbe.Inspect(folder.FilePath));
        InsertLockRow(folder.FilePath);
        var history = Scalar(folder.FilePath, "SELECT COUNT(*) FROM \"__EFMigrationsHistory\";");

        Assert.Equal(MigrationLockState.LockAndNoOtherProcessHoldsTheFile, MigrationLockProbe.Inspect(folder.FilePath));

        Assert.Equal(1, Scalar(folder.FilePath, "SELECT COUNT(*) FROM \"__EFMigrationsLock\";"));
        Assert.Equal(history, Scalar(folder.FilePath, "SELECT COUNT(*) FROM \"__EFMigrationsHistory\";"));
    }

    [Fact]
    public async Task A_left_over_row_while_another_handle_holds_the_file_is_not_reported_as_stale()
    {
        using var folder = TemporaryDatabase.CreateExisting();
        using var host = await HostAtPreviousMigrationAsync(folder);
        InsertLockRow(folder.FilePath);

        // Stands in for a live migrating process: it has the file open and shares it, as SQLite does.
        using var holder = new FileStream(folder.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

        Assert.Equal(MigrationLockState.LockAndFileHeldByAnotherProcess, MigrationLockProbe.Inspect(folder.FilePath));
        Assert.Equal(1, Scalar(folder.FilePath, "SELECT COUNT(*) FROM \"__EFMigrationsLock\";"));
    }

    [Fact]
    public async Task Startup_stops_on_a_left_over_lock_before_any_backup_or_migration_and_leaves_the_row_alone()
    {
        using var folder = TemporaryDatabase.CreateExisting();
        using var host = await HostAtPreviousMigrationAsync(folder);
        InsertLockRow(folder.FilePath);
        var history = Scalar(folder.FilePath, "SELECT COUNT(*) FROM \"__EFMigrationsHistory\";");

        var stopped = await Assert.ThrowsAsync<InvalidOperationException>(host.InitializeAsync);

        Assert.Contains("migration lock was left", stopped.Message, StringComparison.Ordinal);
        Assert.Contains("not cleared", stopped.Message, StringComparison.Ordinal);
        SqliteConnection.ClearAllPools();
        Assert.Equal(1, Scalar(folder.FilePath, "SELECT COUNT(*) FROM \"__EFMigrationsLock\";"));
        Assert.Equal(history, Scalar(folder.FilePath, "SELECT COUNT(*) FROM \"__EFMigrationsHistory\";"));
        var backups = Path.Combine(folder.Directory, "Backups");
        Assert.True(!Directory.Exists(backups) || Directory.GetFiles(backups).Length == 0, "No pre-migration backup is taken for a run that cannot migrate.");
    }

    [Fact]
    public async Task Without_a_lock_row_startup_still_applies_pending_migrations_exactly_as_before()
    {
        using var folder = TemporaryDatabase.CreateExisting();
        using var host = await HostAtPreviousMigrationAsync(folder);

        var result = await host.InitializeAsync();

        Assert.Equal(20, result.AppliedMigrations.Count);
        Assert.NotNull(result.PreMigrationBackup);
        SqliteConnection.ClearAllPools();
        Assert.Equal(0, Scalar(folder.FilePath, "SELECT COUNT(*) FROM \"__EFMigrationsLock\";"));
    }
}
