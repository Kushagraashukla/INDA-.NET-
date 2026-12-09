using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Audit;
using Inventory.Application.Modules.Identity;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Audit;

namespace Inventory.Application.Installation;

public static class BackupKinds
{
    public const string Manual = "MANUAL";
    public const string Automatic = "AUTOMATIC";
    public const string PreMigration = "PRE_MIGRATION";
    public const string PreRestore = "PRE_RESTORE";
}

/// <summary>Sidecar manifest of a backup (DATABASE_DESIGN §11), kept outside the database so it survives a restore.</summary>
public sealed record BackupManifest(
    string FileName,
    string Kind,
    DateTime CreatedAt,
    string SchemaVersion,
    long SizeBytes,
    string Sha256,
    long LedgerWatermark,
    long AuditWatermark,
    string? InstallationId);

/// <summary>Result of checking a backup file: hash, SQLite integrity, foreign keys and schema version.</summary>
public sealed record BackupVerification(string FileName, bool IsValid, IReadOnlyList<string> Problems, BackupManifest? Manifest);

/// <summary>Local backup storage using the SQLite online backup API (ADR-16). No network access.</summary>
public interface IBackupStore
{
    /// <summary>Consistent copy of the live database, verified, with its manifest.</summary>
    Task<BackupManifest> CreateAsync(string kind, CancellationToken cancellationToken);

    Task<IReadOnlyList<BackupManifest>> ListAsync(CancellationToken cancellationToken);

    Task<BackupVerification> VerifyAsync(string fileName, CancellationToken cancellationToken);

    /// <summary>Replaces the live database content with a verified backup (all connections are reset).</summary>
    Task RestoreAsync(string fileName, CancellationToken cancellationToken);

    /// <summary>Deletes automatic backups beyond the newest <paramref name="keep"/>; manual backups are never deleted.</summary>
    Task<int> PruneAutomaticAsync(int keep, CancellationToken cancellationToken);

    /// <summary>The installation identifier of the live database (null before setup).</summary>
    Task<string?> GetInstallationIdAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Backup administration (DATABASE_DESIGN §11, permission <c>adm.backup.restore</c>). A restore is
/// accepted only after the backup's hash, integrity, foreign keys and schema version check out and
/// it belongs to this installation; a safety backup is taken first; afterwards a
/// <c>BACKUP_RESTORED</c> event is written into the restored database, the holdings projection is
/// checked against the ledger and every session is ended.
/// </summary>
public sealed class BackupService(
    IBackupStore store,
    IAccessControl access,
    ISecurityEventLog securityEvents,
    ISessionStore sessions,
    ITransactionData transactions,
    IUnitOfWork unitOfWork)
{
    public async Task<BackupManifest> CreateAsync(CancellationToken cancellationToken)
    {
        await access.DemandInstallationWideAsync(PermissionCatalog.BackupRestore, cancellationToken).ConfigureAwait(false);
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        return await CreateAndRecordAsync(BackupKinds.Manual, user, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Automatic or pre-migration backup by the host (no user); prunes old automatic backups.</summary>
    public async Task<BackupManifest> CreateSystemBackupAsync(string kind, int retention, CancellationToken cancellationToken)
    {
        var manifest = await CreateAndRecordAsync(kind, null, cancellationToken).ConfigureAwait(false);
        await store.PruneAutomaticAsync(retention, cancellationToken).ConfigureAwait(false);
        return manifest;
    }

    public async Task<IReadOnlyList<BackupManifest>> ListAsync(CancellationToken cancellationToken)
    {
        await access.DemandInstallationWideAsync(PermissionCatalog.BackupRestore, cancellationToken).ConfigureAwait(false);
        return await store.ListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<BackupVerification> VerifyAsync(string fileName, CancellationToken cancellationToken)
    {
        await access.DemandInstallationWideAsync(PermissionCatalog.BackupRestore, cancellationToken).ConfigureAwait(false);
        return await store.VerifyAsync(fileName, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Restores <paramref name="fileName"/>. <paramref name="confirmFileName"/> must repeat the file
    /// name, so a restore is never triggered by accident. Returns the safety backup taken first.
    /// </summary>
    public async Task<BackupManifest> RestoreAsync(string fileName, string confirmFileName, CancellationToken cancellationToken)
    {
        await access.DemandInstallationWideAsync(PermissionCatalog.BackupRestore, cancellationToken).ConfigureAwait(false);
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        Guard.Rule(string.Equals(fileName, confirmFileName, StringComparison.Ordinal), "bak.confirm", "Confirm the restore by repeating the backup file name exactly.");

        var verification = await store.VerifyAsync(fileName, cancellationToken).ConfigureAwait(false);
        Guard.Rule(verification.IsValid, "bak.invalid", $"The backup cannot be restored: {string.Join("; ", verification.Problems)}");
        var current = await store.GetInstallationIdAsync(cancellationToken).ConfigureAwait(false);
        Guard.Rule(
            current is null || string.Equals(current, verification.Manifest!.InstallationId, StringComparison.Ordinal),
            "bak.installation",
            "The backup belongs to a different installation; it cannot replace this database.");

        var safety = await CreateAndRecordAsync(BackupKinds.PreRestore, user, cancellationToken).ConfigureAwait(false);
        await store.RestoreAsync(fileName, cancellationToken).ConfigureAwait(false);

        // Everything below happens in the restored database.
        sessions.Clear();
        var differences = await LedgerIntegrityService.CompareAsync(transactions, cancellationToken).ConfigureAwait(false);
        securityEvents.Record(SecurityEventTypes.BackupRestored, user, null,
            new { backup = fileName, safetyBackup = safety.FileName, holdingsDifferences = differences.Count });
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return safety;
    }

    private async Task<BackupManifest> CreateAndRecordAsync(string kind, Guid? userId, CancellationToken cancellationToken)
    {
        var manifest = await store.CreateAsync(kind, cancellationToken).ConfigureAwait(false);
        securityEvents.Record(SecurityEventTypes.BackupCreated, userId, null, new { backup = manifest.FileName, kind, manifest.Sha256, manifest.SchemaVersion });
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return manifest;
    }
}
