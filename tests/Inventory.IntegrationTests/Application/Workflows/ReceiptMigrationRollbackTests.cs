using Inventory.Infrastructure.Persistence;
using Inventory.IntegrationTests.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Inventory.IntegrationTests.Application.Workflows;

/// <summary>
/// Workflow 5: the receipt migrations add thirteen <c>rcp_*</c> tables (and one column on <c>inv_item_type</c>). Their <c>Down</c> removes exactly those
/// (their triggers go with them), leaves every other object and every existing row untouched, and the migration can be applied again.
/// </summary>
public sealed class ReceiptMigrationRollbackTests
{
    private const string WeaponAsset = "20261224172538_AddWeaponAssetIdentity";
    private const string ReceiptAcceptance = "20261225045843_AddReceiptAcceptance";
    private const string ReceiptWorkflow = "20261224190456_AddReceiptWorkflow";
    private static readonly string[] ReceiptTables =
    [
        "rcp_expected_receipt", "rcp_expected_receipt_line", "rcp_board_setting", "rcp_board_setting_member", "rcp_receipt_board_member", "rcp_receipt_check", "rcp_receipt_discrepancy",
        "rcp_check_definition", "rcp_receipt_check_def", "rcp_check_decision", "rcp_check_decision_history", "rcp_expected_line_serial", "rcp_receipt_attachment",
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Norm(string s) => string.Join(' ', s.Split((char[])[' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries));

    private static InventoryDbContext Open(string file) => new(new DbContextOptionsBuilder<InventoryDbContext>()
        .UseSqlite(SqliteConnectionStrings.ForRuntime(file)).AddInterceptors(new SqlitePragmaInterceptor()).Options);

    /// <summary>The direct-duty-issue migration's Down rebuilds these two tables (SQLite cannot drop a CHECK in place), so their stored SQL text differs from the original though the structure is the same.</summary>
    private static bool IsRebuiltDutyTable(string key) => key is "table:dmd_duty_indent" or "table:dmd_duty_issue_line" or "table:mnt_training_firing";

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
    public async Task Down_removes_only_the_receipt_tables_and_columns_and_Up_brings_them_back_unchanged()
    {
        using var db = TemporaryDatabase.CreateExisting();
        var file = db.FilePath;
        await using (var context = Open(file))
        {
            await context.GetService<IMigrator>().MigrateAsync(WeaponAsset, Ct);
        }

        var atWeapon = await DumpAsync(file);
        var tablesAtWeapon = await ScalarAsync(file, TableCount);

        await using (var context = Open(file))
        {
            await context.Database.MigrateAsync(Ct);
        }

        var full = await DumpAsync(file);
        var users = await ScalarAsync(file, "SELECT count(*) FROM idn_user");
        // 13 receipt-workflow tables plus the 3 tables of the existing-weapon registration migration that follows.
        var laterModuleTables = await ScalarAsync(file, "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND (name LIKE 'ver\\_%' ESCAPE '\\' OR name LIKE 'amm\\_%' ESCAPE '\\')");   // inspection-verification and ammunition tables of the merged branch
        Assert.Equal(tablesAtWeapon + 16 + laterModuleTables, await ScalarAsync(file, TableCount));
        Assert.All(ReceiptTables, table => Assert.True(full.ContainsKey($"table:{table}"), table));

        await using (var context = Open(file))
        {
            await context.GetService<IMigrator>().MigrateAsync(WeaponAsset, Ct);
        }

        var down = await DumpAsync(file);
        Assert.Equal(tablesAtWeapon, await ScalarAsync(file, TableCount));
        Assert.Equal(0, await ScalarAsync(file, "SELECT count(*) FROM sqlite_master WHERE name LIKE '%rcp\\_%' ESCAPE '\\'"));
        Assert.Equal(users, await ScalarAsync(file, "SELECT count(*) FROM idn_user"));
        Assert.Equal(atWeapon.Keys.Order(StringComparer.Ordinal), down.Keys.Order(StringComparer.Ordinal));
        Assert.Empty(atWeapon.Where(kv => !IsRebuiltDutyTable(kv.Key)).Where(kv => down[kv.Key] != kv.Value).Select(kv => kv.Key));
        Assert.Equal(0, await ScalarAsync(file, "SELECT count(*) FROM pragma_table_info('inv_item_type') WHERE name = 'serial_policy'"));
        await AssertIntegrityAsync(file);

        await using (var context = Open(file))
        {
            await context.Database.MigrateAsync(Ct);
            Assert.False(context.Database.HasPendingModelChanges());
        }

        var up = await DumpAsync(file);
        Assert.Equal(full.Count, up.Count);
        Assert.Empty(full.Where(kv => !up.TryGetValue(kv.Key, out var sql) || sql != kv.Value).Select(kv => kv.Key));
        await AssertIntegrityAsync(file);
    }

    [Fact]
    public async Task Rolling_back_only_the_acceptance_migration_removes_its_table_and_columns_and_keeps_the_receipt_triggers()
    {
        using var db = TemporaryDatabase.CreateExisting();
        await using (var context = Open(db.FilePath))
        {
            await context.GetService<IMigrator>().MigrateAsync(ReceiptWorkflow, Ct);
        }

        var file = db.FilePath;
        var atWorkflow = await DumpAsync(file);
        await using (var context = Open(db.FilePath))
        {
            await context.Database.MigrateAsync(Ct);
            Assert.Contains(await context.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('rcp_expected_receipt')").ToListAsync(Ct), n => n == "accepted_at");
        }

        var full = await DumpAsync(file);
        Assert.Contains("table:rcp_receipt_discrepancy", full.Keys);
        Assert.Contains("trigger:trg_rcp_receipt_discrepancy_no_delete", full.Keys);

        await using (var context = Open(db.FilePath))
        {
            await context.GetService<IMigrator>().MigrateAsync(ReceiptWorkflow, Ct);
        }

        var down = await DumpAsync(file);
        Assert.DoesNotContain("table:rcp_receipt_discrepancy", down.Keys);
        Assert.Contains("trigger:trg_rcp_expected_receipt_no_delete", down.Keys);
        Assert.Equal(atWorkflow.Keys.Order(StringComparer.Ordinal), down.Keys.Order(StringComparer.Ordinal));
        Assert.Empty(atWorkflow.Where(kv => !kv.Key.StartsWith("table:rcp_expected_receipt", StringComparison.Ordinal) && !IsRebuiltDutyTable(kv.Key)).Where(kv => down[kv.Key] != kv.Value).Select(kv => kv.Key));
        Assert.Equal(0, await ScalarAsync(file, "SELECT count(*) FROM pragma_table_info('rcp_expected_receipt') WHERE name IN ('accepted_at','accepted_by_user_id','custody_at','custody_by_user_id','custody_person_id')"));
        await AssertIntegrityAsync(file);
    }

    private static async Task ExecAsync(string file, string sql)
    {
        SqliteConnection.ClearAllPools();
        await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString());
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA foreign_keys = OFF; " + sql;
        await command.ExecuteNonQueryAsync(Ct);
    }

    [Fact]
    public async Task Historical_receipts_keep_every_original_row_and_get_their_checks_and_unambiguous_serials_in_the_new_structure()
    {
        using var db = TemporaryDatabase.CreateExisting();
        var file = db.FilePath;
        await using (var context = Open(file))
        {
            await context.GetService<IMigrator>().MigrateAsync(ReceiptAcceptance, Ct);
        }

        static string G() => Guid.NewGuid().ToString();
        string person = G(), user = G(), other = G(), unit = G(), store = G(), item = G(), receipt = G(), board = G();
        string lineOk = G(), lineSpaced = G(), lineRepeat = G(), lineTooMany = G(), lineNone = G();
        await ExecAsync(file, $"""
            INSERT INTO per_person (id, personnel_number, full_name, status_code, row_version) VALUES ('{person}', 'P1', 'Person One', 'ACTIVE', 1);
            INSERT INTO idn_user (id, username, display_name, status_code, must_change_password, failed_login_count, is_system, created_at, row_version, person_id, password_hash)
                VALUES ('{user}', 'u1', 'User One', 'ACTIVE', 0, 0, 0, '2026-01-01T00:00:00Z', 1, '{person}', 'x');
            INSERT INTO idn_user (id, username, display_name, status_code, must_change_password, failed_login_count, is_system, created_at, row_version, password_hash)
                VALUES ('{other}', 'u2', 'User Two', 'ACTIVE', 0, 0, 0, '2026-01-01T00:00:00Z', 1, 'x');
            INSERT INTO rcp_expected_receipt (id, receipt_number, unit_id, store_id, receipt_type_code, expected_on, consignor_name, authority_reference, authority_date, status_code, created_by_user_id, created_at, updated_at, row_version)
                VALUES ('{receipt}', 'ERC-2026-0001', '{unit}', '{store}', 'SUPPLY_ORDER', '2026-01-01', 'Depot', 'SO/1', '2026-01-01', 'EXPECTED', '{user}', '2026-01-01T00:00:00Z', '2026-01-01T00:00:00Z', 1);
            INSERT INTO rcp_receipt_board_member (id, receipt_id, role_label, person_id, is_mandatory) VALUES ('{board}', '{receipt}', 'Quartermaster', '{person}', 1);
            INSERT INTO rcp_expected_receipt_line (id, receipt_id, line_no, item_type_id, expected_quantity, expected_serials) VALUES
                ('{lineOk}', '{receipt}', 1, '{item}', 2, 'A1, A2'),
                ('{lineSpaced}', '{receipt}', 2, '{item}', 2, 'A 1; B2'),
                ('{lineRepeat}', '{receipt}', 3, '{item}', 2, 'D1,d1'),
                ('{lineTooMany}', '{receipt}', 4, '{item}', 1, 'E1,E2'),
                ('{lineNone}', '{receipt}', 5, '{item}', 1, NULL);
            INSERT INTO rcp_receipt_check (id, receipt_id, check_code, result_code, remarks, checked_by_user_id, checked_at) VALUES
                ('{G()}', '{receipt}', 'DOCUMENTS', 'PASS', NULL, '{user}', '2026-01-02T00:00:00Z'),
                ('{G()}', '{receipt}', 'PHYSICAL_ITEMS', 'FAIL', 'Seal broken', '{user}', '2026-01-02T00:00:00Z'),
                ('{G()}', '{receipt}', 'CONSIGNOR_AUTHORITY', 'PASS', NULL, '{other}', '2026-01-02T00:00:00Z');
            """);

        await using (var context = Open(file))
        {
            await context.Database.MigrateAsync(Ct);
        }

        // Nothing original is lost.
        Assert.Equal(5, await ScalarAsync(file, "SELECT count(*) FROM rcp_expected_receipt_line"));
        Assert.Equal(3, await ScalarAsync(file, "SELECT count(*) FROM rcp_receipt_check"));
        Assert.Equal(1, await ScalarAsync(file, $"SELECT count(*) FROM rcp_expected_receipt_line WHERE id = '{lineSpaced}' AND expected_serials = 'A 1; B2'"));
        Assert.Equal(1, await ScalarAsync(file, $"SELECT count(*) FROM rcp_expected_receipt_line WHERE id = '{lineOk}' AND expected_serials = 'A1, A2'"));

        // The receipt gets its own copy of the three standard checks.
        Assert.Equal(3, await ScalarAsync(file, $"SELECT count(*) FROM rcp_receipt_check_def WHERE receipt_id = '{receipt}'"));

        // Only the unambiguous list is split; the spaced, repeated and over-long ones are left alone for a person to decide.
        Assert.Equal(2, await ScalarAsync(file, $"SELECT count(*) FROM rcp_expected_line_serial WHERE line_id = '{lineOk}'"));
        Assert.Equal(1, await ScalarAsync(file, $"SELECT count(*) FROM rcp_expected_line_serial WHERE line_id = '{lineOk}' AND serial_number = 'A2' AND position = 2"));
        Assert.Equal(0, await ScalarAsync(file, $"SELECT count(*) FROM rcp_expected_line_serial WHERE line_id IN ('{lineSpaced}','{lineRepeat}','{lineTooMany}','{lineNone}')"));

        // Old checks become decisions only where the recording user is a person on the board, each with a history row.
        Assert.Equal(2, await ScalarAsync(file, "SELECT count(*) FROM rcp_check_decision"));
        Assert.Equal(2, await ScalarAsync(file, "SELECT count(*) FROM rcp_check_decision_history"));
        Assert.Equal(1, await ScalarAsync(file, "SELECT count(*) FROM rcp_check_decision WHERE result_code = 'FAIL' AND remarks = 'Seal broken'"));
        Assert.Equal(1, await ScalarAsync(file, "SELECT count(*) FROM pragma_integrity_check WHERE integrity_check = 'ok'"));

        // And the rollback still works with real data in place.
        await using (var context = Open(file))
        {
            await context.GetService<IMigrator>().MigrateAsync(ReceiptAcceptance, Ct);
        }

        Assert.Equal(5, await ScalarAsync(file, "SELECT count(*) FROM rcp_expected_receipt_line"));
        Assert.Equal(3, await ScalarAsync(file, "SELECT count(*) FROM rcp_receipt_check"));
        Assert.Equal(1, await ScalarAsync(file, "SELECT count(*) FROM pragma_integrity_check WHERE integrity_check = 'ok'"));
    }
}
