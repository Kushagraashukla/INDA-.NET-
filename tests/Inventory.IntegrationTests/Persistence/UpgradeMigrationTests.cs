using Inventory.Infrastructure.Persistence;
using Inventory.IntegrationTests.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Inventory.IntegrationTests.Persistence;

/// <summary>
/// Upgrading a database that already holds records: the portal/demand/dispatch migration rebuilds
/// tables to change their checks, so existing rows must survive unchanged, new columns take their
/// defaults, and the rebuilt tables get their triggers back (an append-only table stays append-only).
/// </summary>
public sealed class UpgradeMigrationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Upgrade_keeps_existing_rows_applies_defaults_and_restores_the_triggers()
    {
        using var file = TemporaryDatabase.CreateExisting();
        var options = new DbContextOptionsBuilder<InventoryDbContext>()
            .UseSqlite(SqliteConnectionStrings.ForRuntime(file.FilePath)).AddInterceptors(new SqlitePragmaInterceptor()).Options;
        await using (var context = new InventoryDbContext(options))
        {
            await context.GetService<IMigrator>().MigrateAsync("20261209055948_InitialCreate", Ct);
            await context.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO idn_role (id, role_code, name, description, is_system, is_active, row_version)
                VALUES ('00000000-0000-7000-8000-000000000001', 'OLD_ROLE', 'Existing role', NULL, 0, 1, 3);
                INSERT INTO apr_rule (id, action_code, scope_unit_id, include_subunits, requires_approval, effective_from, effective_to, remarks, row_version)
                VALUES ('00000000-0000-7000-8000-000000000002', 'TRX.RECEIPT', NULL, 1, 1, '2000-01-01', NULL, 'kept', 1);
                INSERT INTO apr_rule_step (id, rule_id, step_no, required_role_id, required_appointment_id, allow_prior_step_approver)
                VALUES ('00000000-0000-7000-8000-000000000003', '00000000-0000-7000-8000-000000000002', 1, '00000000-0000-7000-8000-000000000001', NULL, 0);
                INSERT INTO aud_security_event (occurred_at, event_type_code, user_id, username, details_json, correlation_id)
                VALUES ('2026-12-01T10:00:00.0000000Z', 'LOGIN_SUCCESS', NULL, 'someone', NULL, NULL);
                """,
                Ct);

            await context.Database.MigrateAsync(Ct);
            Assert.Empty(await context.Database.GetPendingMigrationsAsync(Ct));
        }

        var role = Assert.Single(await QueryAsync(file.FilePath, "SELECT role_code, name, row_version, portal_code FROM idn_role WHERE role_code = 'OLD_ROLE';"));
        Assert.Equal(("Existing role", 3L, (object?)null), ((string)role["name"]!, (long)role["row_version"]!, role["portal_code"]));
        var step = Assert.Single(await QueryAsync(file.FilePath, "SELECT step_action_code FROM apr_rule_step;"));
        Assert.Equal("APPROVE", step["step_action_code"]);
        Assert.Single(await QueryAsync(file.FilePath, "SELECT 1 FROM aud_security_event WHERE username = 'someone';"));
        Assert.Equal("ok", Assert.Single(await QueryAsync(file.FilePath, "PRAGMA integrity_check;"))["integrity_check"]);
        Assert.Empty(await QueryAsync(file.FilePath, "PRAGMA foreign_key_check;"));

        var triggers = (await QueryAsync(file.FilePath, "SELECT name FROM sqlite_master WHERE type = 'trigger';")).Select(r => (string)r["name"]!).ToHashSet(StringComparer.Ordinal);
        Assert.All(SchemaSql.Triggers, t => Assert.Contains(t.Name, triggers));
        var error = await Assert.ThrowsAsync<SqliteException>(() => QueryAsync(file.FilePath, "UPDATE aud_security_event SET username = 'changed';"));
        Assert.Contains(SchemaSql.Messages.AppendOnly, error.Message, StringComparison.Ordinal);
    }

    private static async Task<List<Dictionary<string, object?>>> QueryAsync(string path, string sql)
    {
        await using var connection = new SqliteConnection(SqliteConnectionStrings.ForRuntime(path));
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        var rows = new List<Dictionary<string, object?>>();
        await using var reader = await command.ExecuteReaderAsync(Ct);
        while (await reader.ReadAsync(Ct))
        {
            var row = new Dictionary<string, object?>(StringComparer.Ordinal);
            for (var i = 0; i < reader.FieldCount; i++)
            {
                row[reader.GetName(i)] = await reader.IsDBNullAsync(i, Ct) ? null : reader.GetValue(i);
            }

            rows.Add(row);
        }

        return rows;
    }
}
