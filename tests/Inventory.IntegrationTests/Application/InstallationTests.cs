using System.Security.Cryptography;
using Inventory.Application;
using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Installation;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Identity;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Audit;
using Inventory.Domain.Modules.Identity;
using Inventory.Infrastructure;
using Inventory.Infrastructure.Persistence;
using Inventory.IntegrationTests.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Inventory.IntegrationTests.Application;

/// <summary>The real host composition over a temporary folder, as the API starts it.</summary>
internal sealed class InstallationHost : IDisposable
{
    public const string Password = "Correct-Horse-9-Battery";

    private readonly ServiceProvider _provider;

    public InstallationHost(TemporaryDatabase folder, bool allowCreate = true, bool applyMigrations = false)
    {
        Folder = folder;
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApplication();
        services.AddInfrastructure(folder.Directory);
        services.Configure<DatabaseOptions>(o =>
        {
            o.Path = folder.FilePath;
            o.AllowCreate = allowCreate;
            o.ApplyMigrations = applyMigrations;
        });
        services.AddSingleton<ICurrentUser>(CurrentUser);
        _provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    public TemporaryDatabase Folder { get; }

    public TestCurrentUser CurrentUser { get; } = new();

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    public DatabaseFileLocation Location => _provider.GetRequiredService<DatabaseFileLocation>();

    public Task<DatabaseInitialization> InitializeAsync() => _provider.GetRequiredService<DatabaseInitializer>().InitializeAsync(Ct);

    public async Task<T> RunAsync<TService, T>(Func<TService, Task<T>> action)
        where TService : notnull
    {
        await using var scope = _provider.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<TService>());
    }

    public async Task<T> QueryAsync<T>(Func<InventoryDbContext, Task<T>> query)
    {
        await using var scope = _provider.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<InventoryDbContext>());
    }

    public InitialSetup Setup(string? token = null) => new(
        token ?? File.ReadAllText(Location.SetupTokenFile), "BDE", "Brigade", "HQ", "Headquarters", "admin1", "Administrator", Password,
        new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31));

    /// <summary>Initializes, completes the first-administrator setup and signs the administrator in.</summary>
    public static async Task<InstallationHost> SetUpAsync(TemporaryDatabase folder)
    {
        var host = new InstallationHost(folder);
        await host.InitializeAsync();
        var done = await host.RunAsync<InstallationService, SetupCompleted>(s => s.SetUpAsync(host.Setup(), Ct));
        host.CurrentUser.UserId = done.AdministratorUserId;
        return host;
    }

    public void Dispose() => _provider.Dispose();
}

public sealed class InstallationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Missing_database_is_not_created_unless_allowed()
    {
        using var folder = TemporaryDatabase.CreateMissing();
        using var host = new InstallationHost(folder, allowCreate: false);

        await Assert.ThrowsAsync<InvalidOperationException>(host.InitializeAsync);

        Assert.False(File.Exists(folder.FilePath));
    }

    [Fact]
    public async Task First_start_creates_migrates_seeds_and_prepares_a_one_time_setup_token()
    {
        using var folder = TemporaryDatabase.CreateMissing();
        using var host = new InstallationHost(folder);

        var result = await host.InitializeAsync();

        Assert.True(result.Created);
        Assert.Equal(31, result.AppliedMigrations.Count);
        Assert.True(result.SetupPending);
        Assert.True(File.Exists(host.Location.SetupTokenFile));
        Assert.True(await host.QueryAsync(db => db.SecurityEvents.AnyAsync(e => e.EventTypeCode == SecurityEventTypes.MigrationApplied, Ct)));
        Assert.Equal(PermissionCatalog.All.Count, await host.QueryAsync(db => db.Permissions.CountAsync(Ct)));
        Assert.False(await host.QueryAsync(db => db.Users.AnyAsync(u => !u.IsSystem, Ct)), "No default account is created.");
        var approver = await host.QueryAsync(db => db.Roles.SingleAsync(r => r.RoleCode == SystemSeeder.ApproverRoleCode, Ct));
        var approverPermissions = await host.QueryAsync(db => db.RolePermissions.Where(rp => rp.RoleId == approver.Id).Join(db.Permissions, rp => rp.PermissionId, p => p.Id, (_, p) => p.PermissionCode).ToListAsync(Ct));
        Assert.Equal([PermissionCatalog.ApprovalDecide], approverPermissions);
        Assert.False(await host.QueryAsync(db => db.UserRoles.AnyAsync(Ct)), "Seeding grants nothing to anyone.");

        // Provisional portal profiles (pending unit confirmation) and the demand chain of the brief, one step per profile.
        var profiles = await host.QueryAsync(db => db.Roles.Where(r => r.PortalCode != null).ToListAsync(Ct));
        Assert.Equal(28, profiles.Count); // 13 portal profiles + 12 Kote SOP appointments + the inspection coordinator + the two provisional ammunition-accounts roles
        Assert.DoesNotContain(profiles, r => r.RoleCode == "COY_HAVILDAR");

        // Kote SOP §2: each appointment is its own role; the supervisory duty roles can view and report but never post or account (REQ-03-07).
        foreach (var code in new[] { "TECH_AUTHORITY", "BOARD_OFFICER", "COY_2IC", "ORDERLY_OFFICER", "TRAINING_OFFICER", "DUTY_JCO", "DUTY_NCO", "AMMO_CUSTODIAN",
            "PRIVATE_ARMS_CUSTODIAN", "STOREMAN", "SUBUNIT_HAVILDAR", "SOLDIER" })
        {
            Assert.Contains(profiles, r => r.RoleCode == code);
        }

        var supervisory = new[] { "ORDERLY_OFFICER", "DUTY_JCO", "DUTY_NCO", "BOARD_OFFICER" };
        var supervisoryPermissions = await host.QueryAsync(db => (from r in db.Roles
                                                                 join rp in db.RolePermissions on r.Id equals rp.RoleId
                                                                 join p in db.Permissions on rp.PermissionId equals p.Id
                                                                 where supervisory.Contains(r.RoleCode)
                                                                 select p.PermissionCode).ToListAsync(Ct));
        Assert.DoesNotContain(supervisoryPermissions, c => c is PermissionCatalog.DocumentCreate or PermissionCatalog.DocumentPost or PermissionCatalog.AssignmentManage
            or PermissionCatalog.MaintenanceCertify or PermissionCatalog.CatalogueManage);
        Assert.Equal(["TECH_AUTHORITY", "ARMOURER"], (await host.QueryAsync(db => (from r in db.Roles
                                                                                join rp in db.RolePermissions on r.Id equals rp.RoleId
                                                                                join p in db.Permissions on rp.PermissionId equals p.Id
                                                                                where p.PermissionCode == PermissionCatalog.MaintenanceCertify
                                                                                select r.RoleCode).ToListAsync(Ct))).Order(StringComparer.Ordinal).Reverse());
        Assert.Equal(PortalCodes.All.Order(StringComparer.Ordinal), profiles.Select(r => r.PortalCode!).Distinct().Order(StringComparer.Ordinal));
        Assert.All(profiles, r => Assert.Contains("pending unit confirmation", r.Description, StringComparison.Ordinal));
        var chain = await host.QueryAsync(db => db.ApprovalRules.Where(r => r.ActionCode == ApprovalActions.Demand)
            .Join(db.ApprovalRuleSteps, r => r.Id, s => s.RuleId, (r, s) => new { s.StepNo, s.StepActionCode, s.RequiredRoleId, r.Remarks }).OrderBy(s => s.StepNo).ToListAsync(Ct));
        Assert.Equal(
            [StepActions.Approve, StepActions.Verify, StepActions.Verify, StepActions.Prepare, StepActions.Review, StepActions.Approve, StepActions.Authorise],
            chain.Select(s => s.StepActionCode));
        Assert.Equal(["COY_COMMANDER", "QUARTERMASTER", "BN_SUB_MAJOR", "BN_ADJUTANT", "BN_2IC", "BN_CO", "BDE_AUTHORITY"],
            chain.Select(s => profiles.Single(p => p.Id == s.RequiredRoleId).RoleCode));
        Assert.Contains("pending unit confirmation", chain[0].Remarks, StringComparison.Ordinal);
        Assert.Equal("true", await host.QueryAsync(db => db.Settings.Where(s => s.SettingKey == SettingKeys.TechnicalAcceptanceRequired).Select(s => s.SettingValue).SingleAsync(Ct)));
    }

    [Fact]
    public async Task Seeding_is_idempotent_and_never_overwrites_changed_values()
    {
        using var folder = TemporaryDatabase.CreateMissing();
        using var host = new InstallationHost(folder);
        await host.InitializeAsync();
        await host.QueryAsync(async db =>
        {
            (await db.Settings.SingleAsync(s => s.SettingKey == SettingKeys.BackdateMaxDays, Ct)).SettingValue = "3";
            return await db.SaveChangesAsync(Ct);
        });
        async Task<int[]> CountsAsync() => await host.QueryAsync(async db => new[]
        {
            await db.Permissions.CountAsync(Ct), await db.Settings.CountAsync(Ct), await db.LookupLists.CountAsync(Ct), await db.LookupValues.CountAsync(Ct),
            await db.Terms.CountAsync(Ct), await db.Roles.CountAsync(Ct), await db.ApprovalRules.CountAsync(Ct), await db.ApprovalRuleSteps.CountAsync(Ct),
        });
        var before = await CountsAsync();
        var installationId = await host.QueryAsync(db => db.Settings.Where(s => s.SettingKey == SettingKeys.InstallationId).Select(s => s.SettingValue).SingleAsync(Ct));

        var second = await host.InitializeAsync();
        var added = await host.RunAsync<SystemSeeder, int>(s => s.SeedAsync(Ct));

        Assert.Empty(second.AppliedMigrations);
        Assert.Equal(0, added);
        Assert.Equal(before, await CountsAsync());
        Assert.Equal("3", await host.QueryAsync(db => db.Settings.Where(s => s.SettingKey == SettingKeys.BackdateMaxDays).Select(s => s.SettingValue).SingleAsync(Ct)));
        Assert.Equal(installationId, await host.QueryAsync(db => db.Settings.Where(s => s.SettingKey == SettingKeys.InstallationId).Select(s => s.SettingValue).SingleAsync(Ct)));
    }

    [Fact]
    public async Task A_foreign_database_is_refused_and_left_unchanged()
    {
        using var folder = TemporaryDatabase.CreateExisting();
        using (var connection = new SqliteConnection($"Data Source={folder.FilePath};Pooling=False"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE notes (id INTEGER PRIMARY KEY, text TEXT);";
            command.ExecuteNonQuery();
        }

        var before = SHA256.HashData(File.ReadAllBytes(folder.FilePath));
        using var host = new InstallationHost(folder);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(host.InitializeAsync);

        Assert.Contains("not an InventorySystem database", error.Message, StringComparison.Ordinal);
        SqliteConnection.ClearAllPools();
        Assert.Equal(before, SHA256.HashData(File.ReadAllBytes(folder.FilePath)));
    }

    [Fact]
    public async Task First_administrator_setup_needs_the_local_token_works_once_and_grants_administration_only()
    {
        using var folder = TemporaryDatabase.CreateMissing();
        using var host = new InstallationHost(folder);
        await host.InitializeAsync();

        await Assert.ThrowsAsync<AccessDeniedException>(() => host.RunAsync<InstallationService, SetupCompleted>(s => s.SetUpAsync(host.Setup("wrong-token"), Ct)));
        var weak = host.Setup() with { AdministratorPassword = "short" };
        await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<InstallationService, SetupCompleted>(s => s.SetUpAsync(weak, Ct)));
        var setup = host.Setup();
        var done = await host.RunAsync<InstallationService, SetupCompleted>(s => s.SetUpAsync(setup, Ct));

        Assert.False(File.Exists(host.Location.SetupTokenFile), "The token is consumed.");
        await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<InstallationService, SetupCompleted>(s => s.SetUpAsync(setup, Ct)));
        var login = await host.RunAsync<AuthenticationService, LoginResult>(s => s.LoginAsync("admin1", InstallationHost.Password, Ct));
        Assert.Equal(LoginOutcome.Succeeded, login.Outcome);
        Assert.False((await host.InitializeAsync()).SetupPending);

        var granted = await host.QueryAsync(db => (from ur in db.UserRoles
                                                    join rp in db.RolePermissions on ur.RoleId equals rp.RoleId
                                                    join p in db.Permissions on rp.PermissionId equals p.Id
                                                    where ur.UserId == done.AdministratorUserId
                                                    select p.PermissionCode).ToListAsync(Ct));
        Assert.Equal(InstallationService.AdministratorPermissions.Order(StringComparer.Ordinal), granted.Order(StringComparer.Ordinal));
        Assert.DoesNotContain(PermissionCatalog.DocumentCreate, granted);
        Assert.DoesNotContain(PermissionCatalog.ApprovalDecide, granted);
        Assert.Equal(1, await host.QueryAsync(db => db.AccountingPeriods.CountAsync(Ct)));
    }
}

public sealed class BackupRestoreTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<string> SettingAsync(InstallationHost host, string key) =>
        host.QueryAsync(db => db.Settings.Where(s => s.SettingKey == key).Select(s => s.SettingValue).SingleAsync(Ct));

    private static Task SetSettingAsync(InstallationHost host, string key, string value) =>
        host.RunAsync<AdministrationService, bool>(async s =>
        {
            await s.SetSettingAsync(key, value, Ct);
            return true;
        });

    [Fact]
    public async Task Backup_is_consistent_verified_listed_and_recorded()
    {
        using var folder = TemporaryDatabase.CreateMissing();
        using var host = await InstallationHost.SetUpAsync(folder);

        var manifest = await host.RunAsync<BackupService, BackupManifest>(s => s.CreateAsync(Ct));
        var verification = await host.RunAsync<BackupService, BackupVerification>(s => s.VerifyAsync(manifest.FileName, Ct));
        var list = await host.RunAsync<BackupService, IReadOnlyList<BackupManifest>>(s => s.ListAsync(Ct));

        Assert.True(verification.IsValid, string.Join("; ", verification.Problems));
        Assert.Equal(manifest.FileName, Assert.Single(list).FileName);
        Assert.Equal(BackupKinds.Manual, manifest.Kind);
        Assert.Equal("20261225185300_AddAmmunitionAccountsObjects", manifest.SchemaVersion);
        Assert.Equal(await SettingAsync(host, SettingKeys.InstallationId), manifest.InstallationId);
        Assert.True(File.Exists(Path.Combine(host.Location.DefaultBackupDirectory, manifest.FileName)));
        Assert.Empty(Directory.GetFiles(host.Location.DefaultBackupDirectory, "*.partial"));
        Assert.True(await host.QueryAsync(db => db.SecurityEvents.AnyAsync(e => e.EventTypeCode == SecurityEventTypes.BackupCreated, Ct)));
    }

    [Fact]
    public async Task Restore_brings_back_the_backup_after_a_safety_backup_and_ends_sessions()
    {
        using var folder = TemporaryDatabase.CreateMissing();
        using var host = await InstallationHost.SetUpAsync(folder);
        var backup = await host.RunAsync<BackupService, BackupManifest>(s => s.CreateAsync(Ct));
        await SetSettingAsync(host, SettingKeys.BackdateMaxDays, "2");
        var session = await host.RunAsync<SessionService, SessionStart>(s => s.StartAsync("admin1", InstallationHost.Password, Ct));

        await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<BackupService, BackupManifest>(s => s.RestoreAsync(backup.FileName, "other.db", Ct)));
        var safety = await host.RunAsync<BackupService, BackupManifest>(s => s.RestoreAsync(backup.FileName, backup.FileName, Ct));

        Assert.Equal("7", await SettingAsync(host, SettingKeys.BackdateMaxDays));
        Assert.Equal(BackupKinds.PreRestore, safety.Kind);
        Assert.True(await host.QueryAsync(db => db.SecurityEvents.AnyAsync(e => e.EventTypeCode == SecurityEventTypes.BackupRestored, Ct)));
        Assert.Null(await host.RunAsync<SessionService, Guid?>(s => s.ResolveAsync(session.Token, Ct)));
        Assert.Equal("ok", await host.QueryAsync(async db => (await db.Database.SqlQueryRaw<string>("SELECT integrity_check AS Value FROM pragma_integrity_check").ToListAsync(Ct)).Single()));
    }

    [Fact]
    public async Task Corrupted_or_tampered_backups_are_rejected_and_the_live_database_is_untouched()
    {
        using var folder = TemporaryDatabase.CreateMissing();
        using var host = await InstallationHost.SetUpAsync(folder);
        var backup = await host.RunAsync<BackupService, BackupManifest>(s => s.CreateAsync(Ct));
        var path = Path.Combine(host.Location.DefaultBackupDirectory, backup.FileName);
        await SetSettingAsync(host, SettingKeys.BackdateMaxDays, "2");

        // Tampered content: the hash no longer matches the manifest.
        var bytes = await File.ReadAllBytesAsync(path, Ct);
        bytes[^100] ^= 0xFF;
        await File.WriteAllBytesAsync(path, bytes, Ct);
        var tampered = await host.RunAsync<BackupService, BackupVerification>(s => s.VerifyAsync(backup.FileName, Ct));
        Assert.False(tampered.IsValid);
        Assert.Contains(tampered.Problems, p => p.Contains("hash", StringComparison.Ordinal));

        // Damaged file whose manifest was rewritten to match: SQLite itself rejects it.
        await File.WriteAllBytesAsync(path, bytes[..(bytes.Length / 2)], Ct);
        var manifestFile = path + ".manifest.json";
        var manifestText = (await File.ReadAllTextAsync(manifestFile, Ct)).Replace(backup.Sha256, Convert.ToHexString(SHA256.HashData(bytes[..(bytes.Length / 2)])).ToLowerInvariant(), StringComparison.Ordinal);
        await File.WriteAllTextAsync(manifestFile, manifestText, Ct);
        var damaged = await host.RunAsync<BackupService, BackupVerification>(s => s.VerifyAsync(backup.FileName, Ct));
        Assert.False(damaged.IsValid);
        Assert.DoesNotContain(damaged.Problems, p => p.Contains("hash", StringComparison.Ordinal));

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<BackupService, BackupManifest>(s => s.RestoreAsync(backup.FileName, backup.FileName, Ct)));
        Assert.Equal("bak.invalid", error.Code);
        Assert.Equal("2", await SettingAsync(host, SettingKeys.BackdateMaxDays));
    }

    [Fact]
    public async Task Backups_of_another_installation_and_paths_outside_the_backup_folder_are_refused()
    {
        using var otherFolder = TemporaryDatabase.CreateMissing();
        using var other = await InstallationHost.SetUpAsync(otherFolder);
        var foreign = await other.RunAsync<BackupService, BackupManifest>(s => s.CreateAsync(Ct));
        using var folder = TemporaryDatabase.CreateMissing();
        using var host = await InstallationHost.SetUpAsync(folder);
        Directory.CreateDirectory(host.Location.DefaultBackupDirectory);
        foreach (var suffix in new[] { string.Empty, ".manifest.json" })
        {
            File.Copy(Path.Combine(other.Location.DefaultBackupDirectory, foreign.FileName + suffix), Path.Combine(host.Location.DefaultBackupDirectory, foreign.FileName + suffix));
        }

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<BackupService, BackupManifest>(s => s.RestoreAsync(foreign.FileName, foreign.FileName, Ct)));
        Assert.Equal("bak.installation", error.Code);

        foreach (var name in new[] { "..\\inventory.db", "../inventory.db", "inventory.txt", Path.Combine(folder.Directory, "inventory.db") })
        {
            var refused = await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<BackupService, BackupVerification>(s => s.VerifyAsync(name, Ct)));
            Assert.Equal("bak.name", refused.Code);
        }
    }

    [Fact]
    public async Task Backup_administration_needs_the_backup_permission()
    {
        using var folder = TemporaryDatabase.CreateMissing();
        using var host = await InstallationHost.SetUpAsync(folder);
        host.CurrentUser.UserId = null;

        await Assert.ThrowsAsync<AccessDeniedException>(() => host.RunAsync<BackupService, BackupManifest>(s => s.CreateAsync(Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => host.RunAsync<BackupService, BackupManifest>(s => s.RestoreAsync("x.db", "x.db", Ct)));
    }

    [Fact]
    public async Task Automatic_backups_are_pruned_to_the_retention_count_but_manual_ones_are_kept()
    {
        using var folder = TemporaryDatabase.CreateMissing();
        using var host = await InstallationHost.SetUpAsync(folder);
        await host.RunAsync<BackupService, BackupManifest>(s => s.CreateAsync(Ct));
        for (var i = 0; i < 3; i++)
        {
            await host.RunAsync<BackupService, BackupManifest>(s => s.CreateSystemBackupAsync(BackupKinds.Automatic, 2, Ct));
            await Task.Delay(5, Ct);
        }

        var list = await host.RunAsync<BackupService, IReadOnlyList<BackupManifest>>(s => s.ListAsync(Ct));

        Assert.Equal(2, list.Count(m => m.Kind == BackupKinds.Automatic));
        Assert.Equal(1, list.Count(m => m.Kind == BackupKinds.Manual));
    }
}
