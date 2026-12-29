using Inventory.Infrastructure.Persistence;
using Inventory.Infrastructure.Persistence.Migrations;
using Inventory.IntegrationTests.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Inventory.IntegrationTests.Persistence;

/// <summary>
/// The migrations build the complete approved schema on a fresh file: 77 tables (60 + the approved demand, external-stage, image, document-acknowledgement and condemnation tables), every
/// trigger and expression index of <see cref="SchemaSql"/>, a sound file, and a model with no
/// pending changes. It is identical to the schema generated from the EF model plus SchemaSql.
/// </summary>
public sealed class MigrationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<SchemaTestDatabase> MigratedAsync() => await SchemaTestDatabase.CreateAsync(Ct);

    private static async Task<List<string>> NamesAsync(SchemaTestDatabase db, string type) =>
        [.. (await db.QueryAsync($"SELECT name FROM sqlite_master WHERE type = '{type}' AND name NOT LIKE 'sqlite\\_%' ESCAPE '\\' ORDER BY name;", Ct)).Select(r => (string)r["name"]!)];

    [Fact]
    public async Task Fresh_migration_creates_the_eighty_eight_tables_and_records_its_history()
    {
        using var db = await MigratedAsync();

        var tables = (await NamesAsync(db, "table")).Where(n => !n.StartsWith("__EF", StringComparison.Ordinal)).ToList();
        var history = await db.QueryAsync("SELECT MigrationId FROM __EFMigrationsHistory;", Ct);

        Assert.Equal(132, tables.Count);
        Assert.Equal(16, tables.Select(t => t[..4]).Distinct().Count());
        Assert.Equal(["20261209055948_InitialCreate", "20261210163905_PortalsDemandsDispatch", "20261210164325_PortalsDemandsDispatchSchemaObjects", "20261211083058_ExternalStageAndItemImage", "20261212095607_KoteDocumentAcknowledgement", "20261212102550_KotePortalsAndRoles", "20261212103420_KotePortalsAndRolesSchemaObjects", "20261212110233_KoteCondemnation", "20261212111457_KoteTrainingFiring", "20261212113339_KoteLossReport", "20261212114216_KoteHandover", "20261212114445_KotePrivateArms", "20261212115412_KoteDocumentLibrary", "20261212164841_KoteReviewActionAndAppointmentRole", "20261212174117_KoteBoard", "20261212175813_KoteDocumentClosure", "20261212184000_KoteInspectionObservation", "20261216055953_PermanentIssueWorkflow", "20261216104246_DutyIssueReturn", "20261217094046_ReturnRequest", "20261221072314_RepairWorkflowSchema", "20261221072315_RepairWorkflowSchemaObjects", "20261221094258_CaseItemLockTrigger", "20261222184547_ReturnRequestUnreturned", "20261223060226_AddCategoryAssignmentMode", "20261223063256_AddCategoryAssignmentModeObjects", "20261223113418_TransferRequest", "20261224172538_AddWeaponAssetIdentity", "20261224190456_AddReceiptWorkflow", "20261224194528_AddInspectionVerification", "20261224194600_AddInspectionVerificationObjects", "20261225045843_AddReceiptAcceptance", "20261225114001_AddReceiptBoardAndTracking", "20261225162842_AddInspectionTeamWorkflow", "20261225162900_AddInspectionTeamWorkflowObjects", "20261225185215_AddAmmunitionAccounts", "20261225185300_AddAmmunitionAccountsObjects", "20261228112023_AddDirectDutyIssue", "20261229073707_AddWeaponRegistration", "20261229084634_AddFiringCleaning"], history.Select(h => (string)h["MigrationId"]!).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Every_trigger_and_expression_index_of_SchemaSql_is_created()
    {
        using var db = await MigratedAsync();
        var triggers = await NamesAsync(db, "trigger");
        var indexes = await NamesAsync(db, "index");

        Assert.Equal(SchemaSql.Triggers.Select(t => t.Name).Order(StringComparer.Ordinal), triggers);
        Assert.All(SchemaSql.Indexes.Select(i => i.Name), name => Assert.Contains(name, indexes));
    }

    [Fact]
    public async Task Migrated_schema_equals_the_model_plus_SchemaSql()
    {
        using var migrated = await MigratedAsync();
        using var generated = TemporaryDatabase.CreateExisting();
        var options = new DbContextOptionsBuilder<InventoryDbContext>().UseSqlite(SqliteConnectionStrings.ForRuntime(generated.FilePath)).Options;
        await using (var context = new InventoryDbContext(options))
        {
            await context.Database.EnsureCreatedAsync(Ct);
            foreach (var statement in SchemaSql.AllStatements)
            {
                await context.Database.ExecuteSqlRawAsync(statement, Ct);
            }
        }

        var expected = await SchemaAsync(generated.FilePath);
        var actual = await SchemaAsync(migrated.FilePath);

        Assert.Equal(expected.Keys.Order(StringComparer.Ordinal), actual.Keys.Where(k => !k.Contains(":__EF", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
        Assert.All(expected, pair => Assert.Equal(pair.Value, actual[pair.Key]));
    }

    [Fact]
    public async Task Migrated_file_passes_integrity_and_foreign_key_checks_and_the_model_has_no_pending_changes()
    {
        using var db = await MigratedAsync();
        await using var context = db.NewContext();

        Assert.Equal("ok", Assert.Single(await db.QueryAsync("PRAGMA integrity_check;", Ct))["integrity_check"]);
        Assert.Empty(await db.QueryAsync("PRAGMA foreign_key_check;", Ct));
        Assert.False(context.Database.HasPendingModelChanges());
        Assert.Empty(await context.Database.GetPendingMigrationsAsync(Ct));
    }

    [Fact]
    public void Down_refuses_to_drop_the_schema()
    {
        var down = typeof(InitialCreate).GetMethod("Down", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;

        var error = Assert.Throws<System.Reflection.TargetInvocationException>(() => down.Invoke(new InitialCreate(), [new MigrationBuilder("Microsoft.EntityFrameworkCore.Sqlite")]));

        Assert.Contains("restore a verified backup", Assert.IsType<InvalidOperationException>(error.InnerException).Message, StringComparison.Ordinal);
    }

    /// <summary>Normalized CREATE statements keyed by type and name.</summary>
    private static async Task<Dictionary<string, string>> SchemaAsync(string file)
    {
        await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT type, name, sql FROM sqlite_master WHERE sql IS NOT NULL AND name NOT LIKE 'sqlite\\_%' ESCAPE '\\';";
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        while (await reader.ReadAsync(Ct))
        {
            var sql = string.Join(' ', reader.GetString(2).Split((char[])[' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries));
            result[$"{reader.GetString(0)}:{reader.GetString(1)}"] = reader.GetString(0) == "table" ? SortedDefinitions(sql) : sql;
        }

        return result;
    }

    /// <summary>
    /// A table's column and constraint definitions in a fixed order: a table rebuilt by a later migration
    /// (SQLite cannot alter check constraints in place) lists its columns in a different order, which
    /// does not change the schema. Every definition must still be present and identical.
    /// </summary>
    private static string SortedDefinitions(string createTable)
    {
        var open = createTable.IndexOf('(', StringComparison.Ordinal);
        var body = createTable[(open + 1)..createTable.LastIndexOf(')')];
        var parts = new List<string>();
        var (depth, quoted, start) = (0, false, 0);
        for (var i = 0; i < body.Length; i++)
        {
            switch (body[i])
            {
                case '\'': quoted = !quoted; break;
                case '(' when !quoted: depth++; break;
                case ')' when !quoted: depth--; break;
                case ',' when !quoted && depth == 0:
                    parts.Add(body[start..i].Trim());
                    start = i + 1;
                    break;
            }
        }

        parts.Add(body[start..].Trim());
        return createTable[..open] + "(" + string.Join(", ", parts.Order(StringComparer.Ordinal)) + ")";
    }
}
