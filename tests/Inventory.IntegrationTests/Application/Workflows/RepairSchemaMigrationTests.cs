using Inventory.Application.Modules.Maintenance;
using Inventory.Domain.Modules.Maintenance;
using Inventory.Infrastructure.Persistence;
using Inventory.IntegrationTests.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Inventory.IntegrationTests.Application.Workflows;

/// <summary>
/// W4 Phase 1: the repair schema is one additive migration pair applied through the real migrator. These tests prove it adds
/// objects only (no existing object changes, no table is rebuilt, nothing is attached to an existing table), that its
/// <c>Down</c> removes only what it added, and that a failing step leaves nothing behind. Disposable databases only.
/// </summary>
public sealed class RepairSchemaMigrationTests
{
    private const string Previous = "20261217094046_ReturnRequest";
    private const string Main = "20261221072314_RepairWorkflowSchema";
    private const string Companion = "20261221072315_RepairWorkflowSchemaObjects";
    private const string TriggerMigration = "20261221094258_CaseItemLockTrigger";
    private const string UnreturnedMigration = "20261222184547_ReturnRequestUnreturned";
    private const string TransferMigration = "20261223113418_TransferRequest";
    private const string CategoryMode = "20261223060226_AddCategoryAssignmentMode";
    private const string CategoryModeObjects = "20261223063256_AddCategoryAssignmentModeObjects";
    private const string WeaponAsset = "20261224172538_AddWeaponAssetIdentity";
    private const string Receipt = "20261224190456_AddReceiptWorkflow";
    private const string ReceiptAcceptance = "20261225045843_AddReceiptAcceptance";
    private const string ReceiptBoardTracking = "20261225114001_AddReceiptBoardAndTracking";
    private const string DirectDuty = "20261228112023_AddDirectDutyIssue";
    private const string WeaponRegistration = "20261229073707_AddWeaponRegistration";
    private const string CaseItemTrigger = "trg_mnt_case_item_locked";
    private const string Verification = "20261224194528_AddInspectionVerification";
    private const string VerificationObjects = "20261224194600_AddInspectionVerificationObjects";
    private const string TeamWorkflow = "20261225162842_AddInspectionTeamWorkflow";
    private const string TeamWorkflowObjects = "20261225162900_AddInspectionTeamWorkflowObjects";
    private const string Ammunition = "20261225185215_AddAmmunitionAccounts";
    private const string AmmunitionObjects = "20261225185300_AddAmmunitionAccountsObjects";
    private const string FiringCleaning = "20261229084634_AddFiringCleaning";

    private static readonly string[] RepairTables =
    [
        "mnt_repair_flow", "mnt_repair_flow_defect", "mnt_repair_stage_history", "mnt_repair_assessment",
        "mnt_repair_review", "mnt_repair_demand", "mnt_repair_dispatch", "mnt_repair_acceptance",
    ];

    private static readonly string[] RepairTriggers =
    [
        "trg_mnt_repair_flow_case_item_ins", "trg_mnt_repair_flow_case_item_upd",
        "trg_mnt_repair_flow_no_delete", "trg_mnt_repair_demand_no_delete", "trg_mnt_repair_dispatch_no_delete", "trg_mnt_repair_review_no_delete",
        "trg_mnt_repair_stage_history_no_update", "trg_mnt_repair_stage_history_no_delete",
        "trg_mnt_repair_assessment_no_update", "trg_mnt_repair_assessment_no_delete",
        "trg_mnt_repair_acceptance_no_update", "trg_mnt_repair_acceptance_no_delete",
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Norm(string s) => string.Join(' ', s.Split((char[])[' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries));

    private static InventoryDbContext Open(string file) => new(new DbContextOptionsBuilder<InventoryDbContext>()
        .UseSqlite(SqliteConnectionStrings.ForRuntime(file)).AddInterceptors(new SqlitePragmaInterceptor()).Options);

    private static async Task<Dictionary<string, string>> DumpAsync(string file)
    {
        SqliteConnection.ClearAllPools();
        await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT type, name, sql FROM sqlite_master WHERE sql IS NOT NULL AND name NOT LIKE 'sqlite\\_%' ESCAPE '\\'";
        var objects = new Dictionary<string, string>(StringComparer.Ordinal);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        while (await reader.ReadAsync(Ct))
        {
            objects[$"{reader.GetString(0)}:{reader.GetString(1)}"] = Norm(reader.GetString(2));
        }

        return objects;
    }

    private static async Task<long> ScalarAsync(string file, string sql)
    {
        SqliteConnection.ClearAllPools();
        await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(await command.ExecuteScalarAsync(Ct), System.Globalization.CultureInfo.InvariantCulture);
    }

    private const string TableCount = "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite\\_%' ESCAPE '\\' AND name NOT LIKE '\\_\\_%' ESCAPE '\\'";

    private static async Task AssertIntegrityAsync(string file)
    {
        Assert.Equal(1, await ScalarAsync(file, "SELECT count(*) FROM pragma_integrity_check WHERE integrity_check = 'ok'"));
        Assert.Equal(0, await ScalarAsync(file, "SELECT count(*) FROM pragma_foreign_key_check"));
    }

    [Fact]
    public async Task Previous_schema_upgrades_by_adding_objects_only()
    {
        using var db = TemporaryDatabase.CreateExisting();
        await using (var context = Open(db.FilePath))
        {
            await context.GetService<IMigrator>().MigrateAsync(Previous, Ct);
        }

        Assert.Equal(90, await ScalarAsync(db.FilePath, TableCount));
        Assert.Equal(0, await ScalarAsync(db.FilePath, "SELECT count(*) FROM sqlite_master WHERE name LIKE '%mnt_repair%'"));
        var before = await DumpAsync(db.FilePath);

        await using (var context = Open(db.FilePath))
        {
            // Phase 1 pair only: the Phase 2 trigger-only migration (C-1) is tested separately below.
            await context.GetService<IMigrator>().MigrateAsync(Companion, Ct);
            Assert.False(context.Database.HasPendingModelChanges());
            Assert.Equal([TriggerMigration, UnreturnedMigration, CategoryMode, CategoryModeObjects, TransferMigration, WeaponAsset, Receipt, Verification, VerificationObjects, ReceiptAcceptance, ReceiptBoardTracking, TeamWorkflow, TeamWorkflowObjects, Ammunition, AmmunitionObjects, DirectDuty, WeaponRegistration, FiringCleaning], await context.Database.GetPendingMigrationsAsync(Ct));
            var applied = (await context.Database.GetAppliedMigrationsAsync(Ct)).ToList();
            Assert.Equal([Main, Companion], applied.TakeLast(2));
            Assert.Equal(Previous, applied[^3]);
        }

        Assert.Equal(98, await ScalarAsync(db.FilePath, TableCount));
        var after = await DumpAsync(db.FilePath);

        // Nothing that existed before was changed or removed: no rebuild, no altered column, no added or dropped trigger.
        Assert.Empty(before.Where(kv => !after.TryGetValue(kv.Key, out var sql) || sql != kv.Value).Select(kv => kv.Key));

        // Everything added belongs to the eight new tables: no object is attached to an existing table (decision N-1 Option B).
        var added = after.Keys.Except(before.Keys).OrderBy(k => k, StringComparer.Ordinal).ToList();
        Assert.All(added, name => Assert.Contains("mnt_repair", name, StringComparison.Ordinal));
        Assert.Equal(0, await ScalarAsync(db.FilePath, "SELECT count(*) FROM sqlite_master WHERE type = 'trigger' AND name LIKE '%repair%' AND tbl_name NOT LIKE 'mnt\\_repair\\_%' ESCAPE '\\'"));
        Assert.False(after.ContainsKey("trigger:trg_mnt_case_item_locked"));
        Assert.Equal(RepairTables.Order(StringComparer.Ordinal), added.Where(k => k.StartsWith("table:", StringComparison.Ordinal)).Select(k => k[6..]).Order(StringComparer.Ordinal));
        Assert.Equal(RepairTriggers.Order(StringComparer.Ordinal), added.Where(k => k.StartsWith("trigger:", StringComparison.Ordinal)).Select(k => k[8..]).Order(StringComparer.Ordinal));
        await AssertIntegrityAsync(db.FilePath);
    }

    [Fact]
    public async Task Down_removes_only_the_new_objects_and_up_restores_them_with_existing_rows_intact()
    {
        using var w = await WorkflowWorld.CreateAsync();
        var item = await w.RegisterRifleAsync("R-REPAIR-1");
        await w.ReceiveAsync(w.Rifle(item));
        var defect = await w.Run<MaintenanceService, Guid>(s => s.ReportDefectAsync(new ReportDefect(item, "schema test", w.Earlier, DefectSources.Other), Ct));
        var maintenanceCase = await w.Run<MaintenanceService, Guid>(s => s.OpenCaseAsync(item, [defect], Ct));
        await using (var context = w.Host.NewContext())
        {
            context.Add(new RepairFlow { SerializedItemId = item, StageCode = "PLACEHOLDER", CaseId = maintenanceCase, OpenedAt = w.Now, OpenedByUserId = w.AdminUserId });
            await context.SaveChangesAsync(Ct);
        }

        var file = w.Host.Database.FilePath;
        string[] existing = ["mnt_case", "mnt_defect", "mnt_case_entry", "inv_serialized_item", "trx_document", "trx_ledger_entry", "idn_user", "inv_holding"];
        var counts = new Dictionary<string, long>();
        foreach (var table in existing)
        {
            counts[table] = await ScalarAsync(file, $"SELECT count(*) FROM {table}");
        }

        var full = await DumpAsync(file);

        await using (var context = Open(file))
        {
            await context.GetService<IMigrator>().MigrateAsync(Previous, Ct);
        }

        var down = await DumpAsync(file);
        Assert.Equal(0, await ScalarAsync(file, "SELECT count(*) FROM sqlite_master WHERE name LIKE '%mnt_repair%'"));
        Assert.Equal(90, await ScalarAsync(file, TableCount));
        foreach (var table in existing)
        {
            Assert.Equal(counts[table], await ScalarAsync(file, $"SELECT count(*) FROM {table}"));
        }

        // Every object that is not a repair object is byte-for-byte what it was.
        Assert.Empty(full.Where(kv => kv.Key is not ("table:dmd_duty_indent" or "table:dmd_duty_issue_line") && !kv.Key.Contains("mnt_repair", StringComparison.Ordinal) && !kv.Key.Contains(CaseItemTrigger, StringComparison.Ordinal) && kv.Key != "table:dmd_return_request" && !kv.Key.Contains("dmd_transfer", StringComparison.Ordinal)
                && kv.Key is not ("table:inv_item_category" or "trigger:trg_inv_item_category_no_delete" or "table:mnt_checklist_item")   // the later AddCategoryAssignmentMode and AddInspectionVerification migrations are rolled back too
                && kv.Key is not ("table:inv_item_type" or "table:inv_serialized_item") && !kv.Key.Contains("asset", StringComparison.Ordinal) && !kv.Key.Contains("chc_number", StringComparison.Ordinal)
                && !kv.Key.Contains("rcp_", StringComparison.Ordinal) // and so are AddWeaponAssetIdentity and AddReceiptWorkflow
                && !kv.Key.Contains("ver_", StringComparison.Ordinal) // the inspection-verification tables and triggers go too
                && kv.Key != "table:mnt_training_firing" // the firing cleaning columns are added by a table rebuild
                && !kv.Key.Contains("amm_", StringComparison.Ordinal)) // so do the ammunition-accounts tables and triggers
            .Where(kv => !down.TryGetValue(kv.Key, out var sql) || sql != kv.Value).Select(kv => kv.Key));
        await AssertIntegrityAsync(file);

        await using (var context = Open(file))
        {
            await context.Database.MigrateAsync(Ct);
            Assert.False(context.Database.HasPendingModelChanges());
        }

        var up = await DumpAsync(file);
        Assert.Empty(full.Where(kv => !up.TryGetValue(kv.Key, out var sql) || sql != kv.Value).Select(kv => kv.Key));
        Assert.Equal(full.Count, up.Count);
        Assert.Equal(0, await ScalarAsync(file, "SELECT count(*) FROM mnt_repair_flow")); // the repair rows go with their tables
        foreach (var table in existing)
        {
            Assert.Equal(counts[table], await ScalarAsync(file, $"SELECT count(*) FROM {table}"));
        }

        await AssertIntegrityAsync(file);
    }

    [Fact]
    public async Task Trigger_definitions_in_the_database_equal_SchemaSql()
    {
        using var db = TemporaryDatabase.CreateExisting();
        await using (var context = Open(db.FilePath))
        {
            await context.Database.MigrateAsync(Ct);
        }

        var objects = await DumpAsync(db.FilePath);
        foreach (var (name, sql) in SchemaSql.Triggers)
        {
            Assert.True(objects.TryGetValue("trigger:" + name, out var actual), name);
            Assert.Equal(Norm(sql).TrimEnd(';'), actual.TrimEnd(';'));
        }

        Assert.Equal(
            SchemaSql.Triggers.Select(t => t.Name).Order(StringComparer.Ordinal),
            objects.Keys.Where(k => k.StartsWith("trigger:", StringComparison.Ordinal)).Select(k => k[8..]).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task The_case_item_trigger_migration_adds_one_trigger_only_and_its_down_removes_only_that()
    {
        using var db = TemporaryDatabase.CreateExisting();
        await using (var context = Open(db.FilePath))
        {
            await context.GetService<IMigrator>().MigrateAsync(Companion, Ct);
        }

        var before = await DumpAsync(db.FilePath);
        Assert.False(before.ContainsKey($"trigger:{CaseItemTrigger}"));

        await using (var context = Open(db.FilePath))
        {
            await context.GetService<IMigrator>().MigrateAsync(TriggerMigration, Ct);
            Assert.Equal([UnreturnedMigration, CategoryMode, CategoryModeObjects, TransferMigration, WeaponAsset, Receipt, Verification, VerificationObjects, ReceiptAcceptance, ReceiptBoardTracking, TeamWorkflow, TeamWorkflowObjects, Ammunition, AmmunitionObjects, DirectDuty, WeaponRegistration, FiringCleaning], await context.Database.GetPendingMigrationsAsync(Ct));
            Assert.Equal(TriggerMigration, (await context.Database.GetAppliedMigrationsAsync(Ct)).Last());
        }

        var after = await DumpAsync(db.FilePath);
        Assert.Empty(before.Where(kv => !after.TryGetValue(kv.Key, out var sql) || sql != kv.Value).Select(kv => kv.Key));   // nothing existing changed
        Assert.Equal([$"trigger:{CaseItemTrigger}"], after.Keys.Except(before.Keys).OrderBy(k => k, StringComparer.Ordinal));  // trigger only: no table, column, index
        Assert.Equal(1, await ScalarAsync(db.FilePath, $"SELECT count(*) FROM sqlite_master WHERE type = 'trigger' AND name = '{CaseItemTrigger}' AND tbl_name = 'mnt_case'"));
        await AssertIntegrityAsync(db.FilePath);

        // Down drops that one trigger and nothing else; Up restores an identical schema.
        await using (var context = Open(db.FilePath))
        {
            await context.GetService<IMigrator>().MigrateAsync(Companion, Ct);
        }

        Assert.Equal(before, await DumpAsync(db.FilePath));
        Assert.Equal(0, await ScalarAsync(db.FilePath, $"SELECT count(*) FROM __EFMigrationsHistory WHERE MigrationId = '{TriggerMigration}'"));
        await using (var context = Open(db.FilePath))
        {
            await context.GetService<IMigrator>().MigrateAsync(TriggerMigration, Ct);
        }

        Assert.Equal(after, await DumpAsync(db.FilePath));
        await AssertIntegrityAsync(db.FilePath);
    }

    [Fact]
    public async Task A_failing_step_rolls_the_migration_back_and_leaves_no_history_row()
    {
        using var db = TemporaryDatabase.CreateExisting();
        await using (var context = Open(db.FilePath))
        {
            await context.GetService<IMigrator>().MigrateAsync(Previous, Ct);
        }

        var before = await DumpAsync(db.FilePath);

        // A conflicting table makes one CREATE TABLE of the migration fail part-way.
        await using (var context = Open(db.FilePath))
        {
            await context.Database.ExecuteSqlRawAsync("CREATE TABLE mnt_repair_dispatch (x INTEGER)", Ct);
        }

        var failure = await Record.ExceptionAsync(async () =>
        {
            await using var context = Open(db.FilePath);
            await context.Database.MigrateAsync(Ct);
        });
        Assert.NotNull(failure);

        var after = await DumpAsync(db.FilePath);
        Assert.Equal(["table:mnt_repair_dispatch"], after.Keys.Except(before.Keys).OrderBy(k => k, StringComparer.Ordinal));
        Assert.Equal(0, await ScalarAsync(db.FilePath, $"SELECT count(*) FROM __EFMigrationsHistory WHERE MigrationId IN ('{Main}', '{Companion}')"));
    }
}
