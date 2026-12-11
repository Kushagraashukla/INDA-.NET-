using Inventory.Application.Common.Abstractions;
using Inventory.Application.Installation;
using Inventory.Application.Modules.Audit;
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
