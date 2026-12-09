namespace Inventory.IntegrationTests.Persistence.Organization;

/// <summary>
/// Verifies that the SQLite schema generated from the EF model matches DATABASE_DESIGN §4.2
/// (T05–T10) exactly: columns, types, nullability, defaults, keys, indexes and foreign keys.
/// </summary>
public sealed class OrganizationSchemaTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // name|declared type|NOT NULL|default|primary-key position
    public static TheoryData<string, string[]> ExpectedColumns => new()
    {
        {
            "org_level_type",
            [
                "id|TEXT|1||1",
                "level_code|TEXT|1||0",
                "name|TEXT|1||0",
                "name_local|TEXT|0||0",
                "rank_order|INTEGER|1||0",
                "is_active|INTEGER|1|1|0",
                "row_version|INTEGER|1|1|0",
            ]
        },
        {
            "org_level_rule",
            [
                "parent_level_type_id|TEXT|1||1",
                "child_level_type_id|TEXT|1||2",
            ]
        },
        {
            "org_unit",
            [
                "id|TEXT|1||1",
                "level_type_id|TEXT|1||0",
                "parent_unit_id|TEXT|0||0",
                "unit_code|TEXT|1||0",
                "name|TEXT|1||0",
                "short_name|TEXT|0||0",
                "name_local|TEXT|0||0",
                "is_active|INTEGER|1|1|0",
                "row_version|INTEGER|1|1|0",
            ]
        },
        {
            "org_location",
            [
                "id|TEXT|1||1",
                "location_code|TEXT|1||0",
                "name|TEXT|1||0",
                "description|TEXT|0||0",
                "responsible_unit_id|TEXT|0||0",
                "is_active|INTEGER|1|1|0",
                "row_version|INTEGER|1|1|0",
            ]
        },
        {
            "org_store",
            [
                "id|TEXT|1||1",
                "store_code|TEXT|1||0",
                "name|TEXT|1||0",
                "unit_id|TEXT|1||0",
                "location_id|TEXT|1||0",
                "store_type_value_id|TEXT|0||0",
                "custodian_appointment_id|TEXT|0||0",
                "is_active|INTEGER|1|1|0",
                "row_version|INTEGER|1|1|0",
            ]
        },
        {
            "org_appointment",
            [
                "id|TEXT|1||1",
                "unit_id|TEXT|1||0",
                "appointment_code|TEXT|1||0",
                "title|TEXT|1||0",
                "title_local|TEXT|0||0",
                "is_active|INTEGER|1|1|0",
                "row_version|INTEGER|1|1|0",
            ]
        },
    };

    // table|from column|referenced table (all RESTRICT on delete)
    public static TheoryData<string, string[]> ExpectedForeignKeys => new()
    {
        { "org_level_type", [] },
        { "org_level_rule", ["child_level_type_id|org_level_type", "parent_level_type_id|org_level_type"] },
        { "org_unit", ["level_type_id|org_level_type", "parent_unit_id|org_unit"] },
        { "org_location", ["responsible_unit_id|org_unit"] },
        {
            "org_store",
            [
                "custodian_appointment_id|org_appointment",
                "location_id|org_location",
                "store_type_value_id|adm_lookup_value",
                "unit_id|org_unit",
            ]
        },
        { "org_appointment", ["unit_id|org_unit"] },
    };

    [Fact]
    public async Task Exactly_the_six_organization_tables_are_created()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);

        var tables = (await db.QueryAsync(
                "SELECT name FROM sqlite_master WHERE type = 'table' AND name LIKE 'org\\_%' ESCAPE '\\' ORDER BY name;", Ct))
            .Select(r => (string)r["name"]!)
            .ToList();

        Assert.Equal(
            ["org_appointment", "org_level_rule", "org_level_type", "org_location", "org_store", "org_unit"],
            tables);
    }

    [Theory]
    [MemberData(nameof(ExpectedColumns))]
    public async Task Columns_match_the_approved_design(string table, string[] expected)
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);

        var actual = (await db.QueryAsync($"PRAGMA table_info('{table}');", Ct))
            .Select(r => $"{r["name"]}|{r["type"]}|{r["notnull"]}|{Unquote(r["dflt_value"])}|{r["pk"]}")
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal(expected.Order(StringComparer.Ordinal).ToList(), actual);
    }

    [Theory]
    [MemberData(nameof(ExpectedForeignKeys))]
    public async Task Foreign_keys_match_the_approved_design_and_restrict_deletes(string table, string[] expected)
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);

        var foreignKeys = await db.QueryAsync($"PRAGMA foreign_key_list('{table}');", Ct);

        Assert.Equal(
            expected.Order(StringComparer.Ordinal).ToList(),
            foreignKeys.Select(r => $"{r["from"]}|{r["table"]}").Order(StringComparer.Ordinal).ToList());
        Assert.All(foreignKeys, fk =>
        {
            Assert.Equal("id", fk["to"]);
            Assert.Equal("RESTRICT", fk["on_delete"]);
        });
    }

    [Theory]
    [InlineData("org_level_type", "ux_org_level_type_level_code", true, "level_code")]
    [InlineData("org_unit", "ux_org_unit_unit_code", true, "unit_code")]
    [InlineData("org_unit", "ix_org_unit_parent_unit_id", false, "parent_unit_id")]
    [InlineData("org_unit", "ix_org_unit_level_type_id", false, "level_type_id")]
    [InlineData("org_location", "ux_org_location_location_code", true, "location_code")]
    [InlineData("org_store", "ux_org_store_store_code", true, "store_code")]
    [InlineData("org_store", "ix_org_store_unit_id", false, "unit_id")]
    [InlineData("org_store", "ix_org_store_location_id", false, "location_id")]
    [InlineData("org_appointment", "ux_org_appointment_unit_id_appointment_code", true, "unit_id,appointment_code")]
    public async Task Indexes_match_the_approved_design(string table, string index, bool unique, string columns)
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);

        var indexRow = (await db.QueryAsync($"PRAGMA index_list('{table}');", Ct))
            .SingleOrDefault(r => (string)r["name"]! == index);
        Assert.NotNull(indexRow);
        Assert.Equal(unique ? 1L : 0L, indexRow["unique"]);

        var indexColumns = (await db.QueryAsync($"PRAGMA index_info('{index}');", Ct))
            .OrderBy(r => (long)r["seqno"]!)
            .Select(r => (string)r["name"]!);
        Assert.Equal(columns, string.Join(",", indexColumns));
    }

    [Theory]
    [InlineData("org_level_type", 1)]
    [InlineData("org_level_rule", 0)]
    [InlineData("org_unit", 3)]
    [InlineData("org_location", 1)]
    [InlineData("org_store", 3)]
    [InlineData("org_appointment", 1)]
    public async Task No_unexpected_indexes_exist(string table, int expectedExplicitIndexes)
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);

        // Auto-indexes (sqlite_autoindex_*) back the TEXT primary keys and are not design indexes.
        var explicitIndexes = (await db.QueryAsync($"PRAGMA index_list('{table}');", Ct))
            .Count(r => !((string)r["name"]!).StartsWith("sqlite_autoindex_", StringComparison.Ordinal));

        Assert.Equal(expectedExplicitIndexes, explicitIndexes);
    }

    [Theory]
    [InlineData("org_unit", "unit_code")]
    [InlineData("org_location", "location_code")]
    [InlineData("org_store", "store_code")]
    public async Task User_typed_codes_are_declared_case_insensitive(string table, string column)
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);

        var sql = (string)(await db.QueryAsync($"SELECT sql FROM sqlite_master WHERE name = '{table}';", Ct)).Single()["sql"]!;

        Assert.Contains($"\"{column}\" TEXT COLLATE NOCASE NOT NULL", sql, StringComparison.Ordinal);
    }

    private static string? Unquote(object? defaultValue) => defaultValue?.ToString()?.Trim('\'');
}
