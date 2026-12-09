using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Installation;
using Inventory.Application.Modules.Administration;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence;

/// <summary>The absolute path of the single application database file (ADR-04).</summary>
public sealed class DatabaseFileLocation(string fullPath)
{
    public string FullPath { get; } = Path.GetFullPath(fullPath);

    public string Directory => Path.GetDirectoryName(FullPath)!;

    /// <summary>Default backup folder when <c>BACKUP_TARGET_PATH</c> is empty.</summary>
    public string DefaultBackupDirectory => Path.Combine(Directory, "Backups");

    /// <summary>One-time first-administrator setup secret (deleted after setup).</summary>
    public string SetupTokenFile => Path.Combine(Directory, "setup-token.txt");
}

/// <summary>
/// Local backups with the SQLite online backup API (ADR-16): a consistent copy is written to a
/// temporary file, switched to a self-contained rollback journal, checked (integrity, foreign keys)
/// and only then given its final name and a JSON manifest (hash, schema version, watermarks,
/// installation id). Backup file names are validated, so only files inside the backup folder are
/// ever read or restored, and the restore target is always the configured database.
/// </summary>
internal sealed class SqliteBackupStore(DatabaseFileLocation location, InventoryDbContext db, IClock clock) : IBackupStore
{
    private const string DatabaseExtension = ".db";
    private const string ManifestSuffix = ".manifest.json";
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public async Task<BackupManifest> CreateAsync(string kind, CancellationToken cancellationToken)
    {
        var folder = await GetFolderAsync(cancellationToken).ConfigureAwait(false);
        Directory.CreateDirectory(folder);
        var fileName = string.Create(CultureInfo.InvariantCulture, $"inventory-{clock.UtcNow:yyyyMMdd-HHmmss-fff}-{kind.ToLowerInvariant()}{DatabaseExtension}");
        var target = Path.Combine(folder, fileName);
        var partial = target + ".partial";
        if (File.Exists(target))
        {
            throw new BusinessRuleException("bak.exists", "A backup with this name already exists; try again.");
        }

        try
        {
            using (var source = Open(location.FullPath, SqliteOpenMode.ReadWrite))
            using (var destination = Open(partial, SqliteOpenMode.ReadWriteCreate))
            {
                source.BackupDatabase(destination);
                Execute(destination, "PRAGMA journal_mode = DELETE;");
            }

            var problems = Check(partial);
            if (problems.Count > 0)
            {
                throw new BusinessRuleException("bak.invalid", $"The backup failed verification: {string.Join("; ", problems)}");
            }

            File.Move(partial, target);
        }
        finally
        {
            File.Delete(partial);
        }

        var facts = ReadFacts(target);
        var manifest = new BackupManifest(fileName, kind, clock.UtcNow, facts.SchemaVersion ?? string.Empty, new FileInfo(target).Length, Hash(target),
            facts.Ledger, facts.Audit, facts.InstallationId);
        await File.WriteAllTextAsync(target + ManifestSuffix, JsonSerializer.Serialize(manifest, Json), cancellationToken).ConfigureAwait(false);
        return manifest;
    }

    public async Task<IReadOnlyList<BackupManifest>> ListAsync(CancellationToken cancellationToken)
    {
        var folder = await GetFolderAsync(cancellationToken).ConfigureAwait(false);
        if (!Directory.Exists(folder))
        {
            return [];
        }

        var result = new List<BackupManifest>();
        foreach (var file in Directory.EnumerateFiles(folder, "*" + ManifestSuffix))
        {
            if (await ReadManifestAsync(file, cancellationToken).ConfigureAwait(false) is { } manifest)
            {
                result.Add(manifest);
            }
        }

        return [.. result.OrderByDescending(m => m.CreatedAt)];
    }

    public async Task<BackupVerification> VerifyAsync(string fileName, CancellationToken cancellationToken)
    {
        var path = await ResolveAsync(fileName, cancellationToken).ConfigureAwait(false);
        var problems = new List<string>();
        var manifest = await ReadManifestAsync(path + ManifestSuffix, cancellationToken).ConfigureAwait(false);
        if (!File.Exists(path))
        {
            problems.Add("the backup file does not exist");
            return new BackupVerification(fileName, false, problems, manifest);
        }

        if (manifest is null || !string.Equals(manifest.FileName, fileName, StringComparison.Ordinal))
        {
            problems.Add("the manifest is missing or does not describe this file");
        }
        else if (!string.Equals(manifest.Sha256, Hash(path), StringComparison.Ordinal))
        {
            problems.Add("the file hash does not match the manifest (the file was changed or damaged)");
        }

        try
        {
            problems.AddRange(Check(path));
            var expected = db.Database.GetMigrations().LastOrDefault();
            var actual = ReadFacts(path).SchemaVersion;
            if (!string.Equals(expected, actual, StringComparison.Ordinal))
            {
                problems.Add($"schema version {actual ?? "(none)"} does not match the application ({expected})");
            }
        }
        catch (SqliteException)
        {
            problems.Add("the file is not a readable SQLite database");
        }

        return new BackupVerification(fileName, problems.Count == 0, problems, manifest);
    }

    public async Task RestoreAsync(string fileName, CancellationToken cancellationToken)
    {
        var path = await ResolveAsync(fileName, cancellationToken).ConfigureAwait(false);
        await db.Database.CloseConnectionAsync().ConfigureAwait(false);
        SqliteConnection.ClearAllPools();
        using (var source = Open(path, SqliteOpenMode.ReadOnly))
        using (var destination = Open(location.FullPath, SqliteOpenMode.ReadWrite))
        {
            source.BackupDatabase(destination);
        }

        SqliteConnection.ClearAllPools();
        var problems = Check(location.FullPath);
        if (problems.Count > 0)
        {
            throw new InvalidOperationException($"The restored database failed verification: {string.Join("; ", problems)}. Restore the safety backup.");
        }
    }

    public async Task<int> PruneAutomaticAsync(int keep, CancellationToken cancellationToken)
    {
        var folder = await GetFolderAsync(cancellationToken).ConfigureAwait(false);
        var old = (await ListAsync(cancellationToken).ConfigureAwait(false))
            .Where(m => m.Kind == BackupKinds.Automatic)
            .Skip(Math.Max(keep, 1))
            .ToList();
        foreach (var manifest in old)
        {
            File.Delete(Path.Combine(folder, manifest.FileName));
            File.Delete(Path.Combine(folder, manifest.FileName + ManifestSuffix));
        }

        return old.Count;
    }

    public Task<string?> GetInstallationIdAsync(CancellationToken cancellationToken) =>
        Task.FromResult(ReadFacts(location.FullPath).InstallationId);

    /// <summary>Accepts only a plain file name of a backup in the backup folder (no paths, no other files).</summary>
    private async Task<string> ResolveAsync(string fileName, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(fileName)
            || fileName != Path.GetFileName(fileName)
            || !fileName.EndsWith(DatabaseExtension, StringComparison.OrdinalIgnoreCase)
            || fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new BusinessRuleException("bak.name", "Give the file name of a backup from the backup list.");
        }

        var folder = await GetFolderAsync(cancellationToken).ConfigureAwait(false);
        var path = Path.GetFullPath(Path.Combine(folder, fileName));
        if (string.Equals(path, location.FullPath, StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessRuleException("bak.name", "The live database is not a backup.");
        }

        return path;
    }

    private async Task<string> GetFolderAsync(CancellationToken cancellationToken)
    {
        var configured = await db.Settings.AsNoTracking()
            .Where(s => s.SettingKey == SettingKeys.BackupTargetPath)
            .Select(s => s.SettingValue)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(configured)
            ? location.DefaultBackupDirectory
            : Path.GetFullPath(Environment.ExpandEnvironmentVariables(configured.Trim()), location.Directory);
    }

    private static async Task<BackupManifest?> ReadManifestAsync(string path, CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            var stream = File.OpenRead(path);
            await using (stream.ConfigureAwait(false))
            {
                return await JsonSerializer.DeserializeAsync<BackupManifest>(stream, Json, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>SQLite integrity and foreign-key checks; returns the problems found (empty when sound).</summary>
    private static List<string> Check(string path)
    {
        var problems = new List<string>();
        using var connection = Open(path, SqliteOpenMode.ReadOnly);
        var integrity = Query(connection, "PRAGMA integrity_check;");
        if (integrity is not ["ok"])
        {
            problems.Add("integrity check failed: " + string.Join(", ", integrity.Take(5)));
        }

        if (Query(connection, "PRAGMA foreign_key_check;").Count > 0)
        {
            problems.Add("foreign key check failed");
        }

        return problems;
    }

    private static (string? SchemaVersion, long Ledger, long Audit, string? InstallationId) ReadFacts(string path)
    {
        using var connection = Open(path, SqliteOpenMode.ReadOnly);
        if (Query(connection, "SELECT name FROM sqlite_master WHERE type = 'table' AND name = '__EFMigrationsHistory';").Count == 0)
        {
            return (null, 0, 0, null);
        }

        var version = Query(connection, "SELECT MAX(MigrationId) FROM __EFMigrationsHistory;").FirstOrDefault();
        var ledger = long.Parse(Query(connection, "SELECT COALESCE(MAX(entry_seq), 0) FROM trx_ledger_entry;")[0]!, CultureInfo.InvariantCulture);
        var audit = long.Parse(Query(connection, "SELECT COALESCE(MAX(entry_id), 0) FROM aud_entry;")[0]!, CultureInfo.InvariantCulture);
        var installation = Query(connection, $"SELECT setting_value FROM adm_setting WHERE setting_key = '{SettingKeys.InstallationId}';").FirstOrDefault();
        return (version, ledger, audit, installation);
    }

    private static SqliteConnection Open(string path, SqliteOpenMode mode)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path, Mode = mode, Pooling = false, ForeignKeys = true, DefaultTimeout = 30,
        }.ToString());
        connection.Open();
        return connection;
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static List<string?> Query(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var rows = new List<string?>();
        while (reader.Read())
        {
            rows.Add(reader.IsDBNull(0) ? null : Convert.ToString(reader.GetValue(0), CultureInfo.InvariantCulture));
        }

        return rows;
    }

    private static string Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }
}
