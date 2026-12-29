using Inventory.Application.Common.Abstractions;
using Inventory.Application.Installation;
using Inventory.Application.Modules.Audit;
using Inventory.Application.Modules.Inventory;
using Inventory.Domain.Modules.Audit;
using Inventory.Infrastructure.Security;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Inventory.Infrastructure.Persistence;

/// <summary>Outcome of the startup database step.</summary>
public sealed record DatabaseInitialization(bool Created, IReadOnlyList<string> AppliedMigrations, string? PreMigrationBackup, bool SetupPending, string? SetupTokenFile);

/// <summary>
/// Startup database step (ADR-16). It never overwrites or silently replaces a database:
/// a missing file is created only when <c>Database:AllowCreate</c> is set; a file that has tables
/// but no migration history, or migrations unknown to this build, is refused; pending migrations
/// are applied only when <c>Database:ApplyMigrations</c> is set, after a verified PRE_MIGRATION
/// backup, and are recorded as a <c>MIGRATION_APPLIED</c> security event. Seeding is idempotent.
/// While no administrator exists, the one-time setup secret is created next to the database.
/// </summary>
public sealed partial class DatabaseInitializer(
    IServiceScopeFactory scopes,
    DatabaseFileLocation location,
    IOptions<DatabaseOptions> options,
    ILogger<DatabaseInitializer> logger)
{
    public async Task<DatabaseInitialization> InitializeAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var created = false;
        if (!File.Exists(location.FullPath))
        {
            if (!settings.AllowCreate)
            {
                throw new InvalidOperationException(
                    $"The database file does not exist. Set '{DatabaseOptions.SectionName}:{nameof(DatabaseOptions.AllowCreate)}' to create a new, empty database.");
            }

            Directory.CreateDirectory(location.Directory);
            using (var connection = new SqliteConnection(SqliteConnectionStrings.ForMigrationTool(location.FullPath)))
            {
                await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            }

            SqliteConnection.ClearAllPools();
            created = true;
            LogCreated(logger, location.FullPath);
        }

        // Inspected read-only first: opening through EF would switch an unknown file to WAL mode.
        if (!created && IsForeignDatabase(location.FullPath))
        {
            throw new InvalidOperationException("The database file is not an InventorySystem database (it has tables but no migration history); it was not changed.");
        }

        IReadOnlyList<string> pending;
        string? backup = null;
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
            var known = db.Database.GetMigrations().ToList();
            var applied = (await db.Database.GetAppliedMigrationsAsync(cancellationToken).ConfigureAwait(false)).ToList();
            var unknown = applied.Except(known, StringComparer.Ordinal).ToList();
            if (unknown.Count > 0)
            {
                throw new InvalidOperationException($"The database was migrated by a newer version ({unknown[^1]}); use the matching application version.");
            }

            pending = [.. known.Except(applied, StringComparer.Ordinal)];
            if (pending.Count > 0)
            {
                // Only when this run would go on to migrate: a lock row left by an interrupted run makes EF wait forever (W4.26, W4.28).
                if (applied.Count == 0 || settings.ApplyMigrations)
                {
                    StopOnLeftOverMigrationLock();
                }

                if (applied.Count > 0)
                {
                    if (!settings.ApplyMigrations)
                    {
                        throw new InvalidOperationException(
                            $"The database needs {pending.Count} migration(s). Set '{DatabaseOptions.SectionName}:{nameof(DatabaseOptions.ApplyMigrations)}' to apply them after an automatic backup.");
                    }

                    var backups = scope.ServiceProvider.GetRequiredService<BackupService>();
                    backup = (await backups.CreateSystemBackupAsync(BackupKinds.PreMigration, int.MaxValue, cancellationToken).ConfigureAwait(false)).FileName;
                }

                await db.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
                await VerifyAfterMigrationAsync(db, backup, cancellationToken).ConfigureAwait(false);
                LogMigrated(logger, pending.Count);
            }
        }

        using (var scope = scopes.CreateScope())
        {
            var provider = scope.ServiceProvider;
            await provider.GetRequiredService<SystemSeeder>().SeedAsync(cancellationToken).ConfigureAwait(false);
            await BackfillAssetIdentitiesAsync(provider, cancellationToken).ConfigureAwait(false);
            if (pending.Count > 0)
            {
                provider.GetRequiredService<ISecurityEventLog>().Record(SecurityEventTypes.MigrationApplied, null, null,
                    new { migrations = pending, preMigrationBackup = backup, newDatabase = created });
                await provider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }

            var setupPending = await provider.GetRequiredService<InstallationService>().IsSetupPendingAsync(cancellationToken).ConfigureAwait(false);
            string? tokenFile = null;
            if (setupPending && provider.GetRequiredService<IInstallationSecret>() is FileInstallationSecret secret)
            {
                secret.EnsureCreated();
                tokenFile = secret.FilePath;
                LogSetupPending(logger, tokenFile);
            }

            return new DatabaseInitialization(created, pending, backup, setupPending, tokenFile);
        }
    }

    /// <summary>
    /// Gives every individually tracked item registered before this feature its Asset ID and barcode (idempotent; existing Asset IDs and history untouched)
    /// and writes the report beside the database when anything was done or needs review. Runs on every start; a second run finds everything complete.
    /// </summary>
    private async Task BackfillAssetIdentitiesAsync(IServiceProvider provider, CancellationToken cancellationToken)
    {
        var report = await provider.GetRequiredService<AssetIdentityService>().BackfillAsync(cancellationToken).ConfigureAwait(false);
        LogAssetBackfill(logger, report.TotalEligible, report.ExistingAssetIdsPreserved, report.NewAssetIdsGenerated, report.BarcodesGenerated, report.Conflicts.Count, report.Failures.Count);
        foreach (var problem in report.Conflicts.Concat(report.Failures))
        {
            LogAssetBackfillProblem(logger, problem.SerializedItemId, problem.ItemCode, problem.SerialNumber, problem.Reason);
        }

        if (report.NewAssetIdsGenerated == 0 && !report.HasProblems)
        {
            return;
        }

        var directory = provider.GetRequiredService<DatabaseFileLocation>().Directory;
        if (directory is not null)
        {
            var file = Path.Combine(directory, $"asset-identity-backfill-{DateTime.UtcNow:yyyyMMdd-HHmmss}.json");
            await File.WriteAllTextAsync(file, System.Text.Json.JsonSerializer.Serialize(report, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }), cancellationToken).ConfigureAwait(false);
        }
    }

    [LoggerMessage(EventId = 2010, Level = LogLevel.Information,
        Message = "Asset identity backfill: {Eligible} item(s), {Preserved} Asset ID(s) preserved, {Generated} generated, {Barcodes} barcode(s) ready, {Conflicts} conflict(s), {Failures} failure(s)")]
    private static partial void LogAssetBackfill(ILogger logger, int eligible, int preserved, int generated, int barcodes, int conflicts, int failures);

    [LoggerMessage(EventId = 2011, Level = LogLevel.Warning,
        Message = "Asset identity needs review: item {ItemId} ({ItemCode}, serial {Serial}): {Reason}")]
    private static partial void LogAssetBackfillProblem(ILogger logger, Guid itemId, string itemCode, string serial, string reason);

    /// <summary>
    /// Read-only. A lock row with no other process holding the file is reported and startup stops before a backup is taken or a
    /// migration is attempted. The row is never cleared here: who may clear it, and after how long, is an owner decision (W4.28 §7).
    /// A lock row while another process holds the file is left to the existing wait; an inconclusive check changes nothing.
    /// </summary>
    private void StopOnLeftOverMigrationLock()
    {
        switch (MigrationLockProbe.Inspect(location.FullPath))
        {
            case MigrationLockState.LockAndNoOtherProcessHoldsTheFile:
                throw new InvalidOperationException(
                    "A migration lock was left in the database and no other process has the database file open, so a previous migration run most likely did not finish. " +
                    "Startup stopped before changing anything; the lock was not cleared. Recovery is not automatic and its procedure is a pending owner decision.");
            case MigrationLockState.LockAndFileHeldByAnotherProcess:
                LogMigrationLockHeld(logger, location.FullPath);
                break;
        }
    }

    [LoggerMessage(EventId = 2003, Level = LogLevel.Warning,
        Message = "A migration lock exists in {Path} and another process has the database open; waiting for it as before. No lock was changed.")]
    private static partial void LogMigrationLockHeld(ILogger logger, string path);

    private static bool IsForeignDatabase(string path)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT (SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%') > 0 " +
            "AND (SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = '__EFMigrationsHistory') = 0;";
        return Convert.ToInt64(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture) == 1;
    }

    [LoggerMessage(EventId = 2000, Level = LogLevel.Warning, Message = "Created a new empty database at {Path}")]
    private static partial void LogCreated(ILogger logger, string path);

        /// <summary>
    /// A migration that rebuilds tables runs SQLite's foreign-key switch outside a transaction, so the
    /// result is checked: the file must pass integrity and foreign-key checks, or startup stops and the
    /// pre-migration backup is the way back (ADR-16).
    /// </summary>
    private static async Task VerifyAfterMigrationAsync(InventoryDbContext db, string? backup, CancellationToken cancellationToken)
    {
        var integrity = await db.Database.SqlQueryRaw<string>("SELECT integrity_check AS \"Value\" FROM pragma_integrity_check").ToListAsync(cancellationToken).ConfigureAwait(false);
        var foreignKeys = await db.Database.SqlQueryRaw<string>("SELECT \"table\" AS \"Value\" FROM pragma_foreign_key_check").ToListAsync(cancellationToken).ConfigureAwait(false);
        if (integrity is not ["ok"] || foreignKeys.Count > 0)
        {
            throw new InvalidOperationException(
                $"The database failed its checks after migrating ({string.Join("; ", integrity.Concat(foreignKeys).Take(5))}). Restore the pre-migration backup{(backup is null ? string.Empty : $" '{backup}'")}.");
        }
    }
[LoggerMessage(EventId = 2001, Level = LogLevel.Warning, Message = "Applied {Count} database migration(s)")]
    private static partial void LogMigrated(ILogger logger, int count);

    [LoggerMessage(EventId = 2002, Level = LogLevel.Warning,
        Message = "Initial setup is pending. The one-time setup token is in {Path} (local file; deleted after setup)")]
    private static partial void LogSetupPending(ILogger logger, string path);
}
