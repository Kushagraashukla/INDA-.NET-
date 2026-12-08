namespace Inventory.IntegrationTests.Persistence.Administration;

/// <summary>
/// Verifies that the SQLite schema generated from the EF model matches DATABASE_DESIGN §4.1
/// (T01–T04) exactly: columns, types, nullability, defaults, keys, indexes and foreign keys.
/// </summary>
public sealed class AdministrationSchemaTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // name, declared type, NOT NULL, default, primary key
    public static TheoryData<string, string[]> ExpectedColumns => new()
    {
        {
            "adm_setting",
            [
                "id|TEXT|1||1",
                "setting_key|TEXT|1||0",
                "setting_value|TEXT|1||0",
                "value_type_code|TEXT|1||0",
                "description|TEXT|0||0",
                "is_system|INTEGER|1|0|0",
                "row_version|INTEGER|1|1|0",
            ]
        },
        {
            "adm_term",
            [
                "id|TEXT|1||1",
                "term_key|TEXT|1||0",
                "language_code|TEXT|1||0",
                "term_text|TEXT|1||0",
                "row_version|INTEGER|1|1|0",
            ]
        },
        {
            "adm_lookup_list",
            [
                "id|TEXT|1||1",
                "list_code|TEXT|1||0",
                "name|TEXT|1||0",
                "description|TEXT|0||0",
                "is_system|INTEGER|1|0|0",
                "row_version|INTEGER|1|1|0",
            ]
        },
        {
            "adm_lookup_value",
            [
                "id|TEXT|1||1",
                "lookup_list_id|TEXT|1||0",
                "value_code|TEXT|1||0",
                "name|TEXT|1||0",
                "name_local|TEXT|0||0",
                "sort_order|INTEGER|1|0|0",
                "is_active|INTEGER|1|1|0",
                "row_version|INTEGER|1|1|0",
            ]
        },
    };

    [Fact]
    public async Task Exactly_the_four_administration_tables_are_created()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);

        var tables = (await db.QueryAsync(
                "SELECT name FROM sqlite_master WHERE type = 'table' AND name LIKE 'adm\\_%' ESCAPE '\\' ORDER BY name;", Ct))
            .Select(r => (string)r["name"]!)
            .ToList();

        Assert.Equal(["adm_lookup_list", "adm_lookup_value", "adm_setting", "adm_term"], tables);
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
    [InlineData("adm_setting", "ux_adm_setting_setting_key", true, "setting_key")]
    [InlineData("adm_term", "ux_adm_term_term_key_language_code", true, "term_key,language_code")]
    [InlineData("adm_lookup_list", "ux_adm_lookup_list_list_code", true, "list_code")]
    [InlineData("adm_lookup_value", "ux_adm_lookup_value_lookup_list_id_value_code", true, "lookup_list_id,value_code")]
    [InlineData("adm_lookup_value", "ix_adm_lookup_value_lookup_list_id_sort_order", false, "lookup_list_id,sort_order")]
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
    [InlineData("adm_setting", 1)]
    [InlineData("adm_term", 1)]
    [InlineData("adm_lookup_list", 1)]
    [InlineData("adm_lookup_value", 2)]
    public async Task No_unexpected_indexes_exist(string table, int expectedExplicitIndexes)
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);

        // Auto-indexes (sqlite_autoindex_*) back the TEXT primary keys and are not design indexes.
        var explicitIndexes = (await db.QueryAsync($"PRAGMA index_list('{table}');", Ct))
            .Count(r => !((string)r["name"]!).StartsWith("sqlite_autoindex_", StringComparison.Ordinal));

        Assert.Equal(expectedExplicitIndexes, explicitIndexes);
    }

    [Fact]
    public async Task Lookup_value_references_lookup_list_with_restrict_on_delete()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);

        var fk = Assert.Single(await db.QueryAsync("PRAGMA foreign_key_list('adm_lookup_value');", Ct));

        Assert.Equal("adm_lookup_list", fk["table"]);
        Assert.Equal("lookup_list_id", fk["from"]);
        Assert.Equal("id", fk["to"]);
        Assert.Equal("RESTRICT", fk["on_delete"]);
    }

    [Theory]
    [InlineData("adm_setting")]
    [InlineData("adm_term")]
    [InlineData("adm_lookup_list")]
    public async Task Other_administration_tables_have_no_foreign_keys(string table)
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);

        Assert.Empty(await db.QueryAsync($"PRAGMA foreign_key_list('{table}');", Ct));
    }

    private static string? Unquote(object? defaultValue) => defaultValue?.ToString()?.Trim('\'');
}
