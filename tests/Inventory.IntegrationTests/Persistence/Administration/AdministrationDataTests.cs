using Inventory.Domain.Modules.Administration;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Persistence.Administration;

/// <summary>
/// Insert/read round trips and constraint enforcement for T01–T04 on a real SQLite file.
/// </summary>
public sealed class AdministrationDataTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ---------- round trips ----------

    [Fact]
    public async Task Setting_round_trips()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var setting = new Setting
        {
            SettingKey = "BACKDATE_WINDOW_DAYS",
            SettingValue = "7",
            ValueTypeCode = SettingValueTypes.Integer,
            Description = "Back-dating window",
            IsSystem = true,
        };

        await using (var write = db.NewContext())
        {
            write.Settings.Add(setting);
            await write.SaveChangesAsync(Ct);
        }

        await using var read = db.NewContext();
        var loaded = await read.Settings.SingleAsync(s => s.Id == setting.Id, Ct);
        Assert.Equal("BACKDATE_WINDOW_DAYS", loaded.SettingKey);
        Assert.Equal("7", loaded.SettingValue);
        Assert.Equal(SettingValueTypes.Integer, loaded.ValueTypeCode);
        Assert.Equal("Back-dating window", loaded.Description);
        Assert.True(loaded.IsSystem);
        Assert.Equal(1, loaded.RowVersion);
    }

    [Fact]
    public async Task Term_round_trips_per_language()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);

        await using (var write = db.NewContext())
        {
            write.Terms.AddRange(
                new Term { TermKey = "heading.parade_state.title", LanguageCode = TermLanguages.English, TermText = "Parade State" },
                new Term { TermKey = "heading.parade_state.title", LanguageCode = TermLanguages.Hindi, TermText = "परेड स्टेट" });
            await write.SaveChangesAsync(Ct);
        }

        await using var read = db.NewContext();
        var hindi = await read.Terms.SingleAsync(t => t.LanguageCode == TermLanguages.Hindi, Ct);
        Assert.Equal("परेड स्टेट", hindi.TermText);
        Assert.Equal(2, await read.Terms.CountAsync(Ct));
    }

    [Fact]
    public async Task Lookup_values_are_stored_under_their_list_and_load_through_navigation()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var list = new LookupList { ListCode = "UNIT_OF_MEASURE", Name = "Unit of measure", IsSystem = true };
        list.Values.Add(new LookupValue { ValueCode = "EA", Name = "Each", SortOrder = 1 });
        list.Values.Add(new LookupValue { ValueCode = "PAIR", Name = "Pair", NameLocal = "जोड़ी", SortOrder = 2, IsActive = false });

        await using (var write = db.NewContext())
        {
            write.LookupLists.Add(list);
            await write.SaveChangesAsync(Ct);
        }

        await using var read = db.NewContext();
        var loaded = await read.LookupLists
            .Include(l => l.Values)
            .SingleAsync(l => l.ListCode == "UNIT_OF_MEASURE", Ct);

        Assert.Equal(list.Id, loaded.Id);
        Assert.True(loaded.IsSystem);
        Assert.Null(loaded.Description);
        Assert.Equal(["EA", "PAIR"], loaded.Values.OrderBy(v => v.SortOrder).Select(v => v.ValueCode));
        Assert.All(loaded.Values, v => Assert.Equal(list.Id, v.LookupListId));

        var pair = await read.LookupValues.Include(v => v.LookupList).SingleAsync(v => v.ValueCode == "PAIR", Ct);
        Assert.Equal("UNIT_OF_MEASURE", pair.LookupList!.ListCode);
        Assert.Equal("जोड़ी", pair.NameLocal);
        Assert.False(pair.IsActive); // an explicit false is stored, not replaced by the column default (1)
    }

    [Fact]
    public async Task Identifiers_are_36_character_guid_text()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        await using (var write = db.NewContext())
        {
            write.LookupLists.Add(new LookupList { ListCode = "RANK", Name = "Rank" });
            await write.SaveChangesAsync(Ct);
        }

        var row = Assert.Single(await db.QueryAsync("SELECT id, typeof(id) AS t, length(id) AS len FROM adm_lookup_list;", Ct));
        Assert.Equal("text", row["t"]);
        Assert.Equal(36L, row["len"]);
    }

    [Fact]
    public async Task Database_defaults_apply_when_columns_are_omitted()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        const string listId = "00000000-0000-7000-8000-000000000001";

        await db.ExecuteAsync(
            $"INSERT INTO adm_lookup_list (id, list_code, name) VALUES ('{listId}', 'RANK', 'Rank');" +
            $"INSERT INTO adm_lookup_value (id, lookup_list_id, value_code, name) VALUES ('00000000-0000-7000-8000-000000000002', '{listId}', 'X', 'X');" +
            "INSERT INTO adm_setting (id, setting_key, setting_value, value_type_code) VALUES ('00000000-0000-7000-8000-000000000003', 'K', 'v', 'STRING');" +
            "INSERT INTO adm_term (id, term_key, language_code, term_text) VALUES ('00000000-0000-7000-8000-000000000004', 'k', 'en', 't');",
            Ct);

        var list = Assert.Single(await db.QueryAsync("SELECT is_system, row_version FROM adm_lookup_list;", Ct));
        Assert.Equal(0L, list["is_system"]);
        Assert.Equal(1L, list["row_version"]);

        var value = Assert.Single(await db.QueryAsync("SELECT sort_order, is_active, row_version FROM adm_lookup_value;", Ct));
        Assert.Equal(0L, value["sort_order"]);
        Assert.Equal(1L, value["is_active"]);
        Assert.Equal(1L, value["row_version"]);

        var setting = Assert.Single(await db.QueryAsync("SELECT is_system, row_version FROM adm_setting;", Ct));
        Assert.Equal(0L, setting["is_system"]);
        Assert.Equal(1L, setting["row_version"]);

        var term = Assert.Single(await db.QueryAsync("SELECT row_version FROM adm_term;", Ct));
        Assert.Equal(1L, term["row_version"]);
    }

    // ---------- foreign keys ----------

    [Fact]
    public async Task Lookup_value_with_unknown_list_is_rejected()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        await using var context = db.NewContext();
        context.LookupValues.Add(new LookupValue { LookupListId = Guid.CreateVersion7(), ValueCode = "X", Name = "X" });

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync(Ct));

        SqliteConstraint.AssertViolation(ex, SqliteConstraint.ForeignKey);
    }

    [Fact]
    public async Task Lookup_list_that_has_values_cannot_be_deleted()
    {
        // FK behaviour only: the no-delete triggers (tested separately) would refuse first.
        using var db = await SchemaTestDatabase.CreateAsync(Ct, withSchemaSql: false);
        var list = new LookupList { ListCode = "FLAG_TYPE", Name = "Flag type" };
        list.Values.Add(new LookupValue { ValueCode = "MISSING_ITEMS", Name = "Missing items" });
        await using (var write = db.NewContext())
        {
            write.LookupLists.Add(list);
            await write.SaveChangesAsync(Ct);
        }

        // Raw SQL, so the database itself (not EF's change tracker) must refuse the delete.
        var ex = await Assert.ThrowsAnyAsync<Exception>(() =>
            db.ExecuteAsync($"DELETE FROM adm_lookup_list WHERE id = '{list.Id.ToString().ToUpperInvariant()}';", Ct));

        SqliteConstraint.AssertViolation(ex, SqliteConstraint.ForeignKeyRestrict);
        Assert.Contains("FOREIGN KEY constraint failed", ex.Message, StringComparison.Ordinal);
        Assert.Equal(1L, (await db.QueryAsync("SELECT count(*) AS n FROM adm_lookup_list;", Ct))[0]["n"]);
        Assert.Equal(1L, (await db.QueryAsync("SELECT count(*) AS n FROM adm_lookup_value;", Ct))[0]["n"]);
    }

    [Fact]
    public async Task Ef_refuses_to_delete_a_loaded_list_with_values()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var list = new LookupList { ListCode = "DEFECT_TYPE", Name = "Defect type" };
        list.Values.Add(new LookupValue { ValueCode = "CRACK", Name = "Crack" });
        await using (var write = db.NewContext())
        {
            write.LookupLists.Add(list);
            await write.SaveChangesAsync(Ct);
        }

        await using var context = db.NewContext();
        var loaded = await context.LookupLists.Include(l => l.Values).SingleAsync(Ct);

        // DeleteBehavior.Restrict: EF does not cascade and does not orphan the values.
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            context.LookupLists.Remove(loaded);
            await context.SaveChangesAsync(Ct);
        });
    }

    // ---------- unique constraints ----------

    [Fact]
    public async Task Duplicate_setting_key_is_rejected()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        await AddAsync(db, new Setting { SettingKey = "TIMEZONE_OFFSET", SettingValue = "+05:30", ValueTypeCode = SettingValueTypes.String });

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() =>
            AddAsync(db, new Setting { SettingKey = "TIMEZONE_OFFSET", SettingValue = "+00:00", ValueTypeCode = SettingValueTypes.String }));

        SqliteConstraint.AssertViolation(ex, SqliteConstraint.Unique);
    }

    [Fact]
    public async Task Duplicate_term_key_and_language_is_rejected_but_another_language_is_allowed()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        await AddAsync(db, new Term { TermKey = "status.trx.POSTED", LanguageCode = TermLanguages.English, TermText = "Posted" });
        await AddAsync(db, new Term { TermKey = "status.trx.POSTED", LanguageCode = TermLanguages.Hindi, TermText = "पोस्टेड" });

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() =>
            AddAsync(db, new Term { TermKey = "status.trx.POSTED", LanguageCode = TermLanguages.English, TermText = "Posted again" }));

        SqliteConstraint.AssertViolation(ex, SqliteConstraint.Unique);
    }

    [Fact]
    public async Task Duplicate_list_code_is_rejected()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        await AddAsync(db, new LookupList { ListCode = "RANK", Name = "Rank" });

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => AddAsync(db, new LookupList { ListCode = "RANK", Name = "Rank 2" }));

        SqliteConstraint.AssertViolation(ex, SqliteConstraint.Unique);
    }

    [Fact]
    public async Task Value_code_is_unique_within_a_list_but_may_repeat_across_lists()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var first = new LookupList { ListCode = "STORE_TYPE", Name = "Store type" };
        var second = new LookupList { ListCode = "VERIFICATION_TYPE", Name = "Verification type" };
        first.Values.Add(new LookupValue { ValueCode = "CENTRAL", Name = "Central" });
        second.Values.Add(new LookupValue { ValueCode = "CENTRAL", Name = "Central" });
        await AddAsync(db, first, second);

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() =>
            AddAsync(db, new LookupValue { LookupListId = first.Id, ValueCode = "CENTRAL", Name = "Duplicate" }));

        SqliteConstraint.AssertViolation(ex, SqliteConstraint.Unique);
    }

    // ---------- check and not-null constraints ----------

    [Theory]
    [InlineData("timezone_offset")] // must start with A–Z
    [InlineData("1KEY")]
    [InlineData("")]
    public async Task Setting_key_must_start_with_an_upper_case_letter(string key)
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() =>
            AddAsync(db, new Setting { SettingKey = key, SettingValue = "x", ValueTypeCode = SettingValueTypes.String }));

        SqliteConstraint.AssertViolation(ex, SqliteConstraint.Check);
    }

    [Theory]
    [InlineData("DECIMAL")]
    [InlineData("string")]
    public async Task Unknown_setting_value_type_is_rejected(string valueType)
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() =>
            AddAsync(db, new Setting { SettingKey = "K", SettingValue = "x", ValueTypeCode = valueType }));

        SqliteConstraint.AssertViolation(ex, SqliteConstraint.Check);
    }

    [Fact]
    public async Task Every_approved_setting_value_type_is_accepted()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);

        await AddAsync(db, SettingValueTypes.All
            .Select((type, i) => (object)new Setting { SettingKey = $"K{i}", SettingValue = "x", ValueTypeCode = type })
            .ToArray());

        Assert.Equal(6L, (await db.QueryAsync("SELECT count(*) AS n FROM adm_setting;", Ct))[0]["n"]);
    }

    [Theory]
    [InlineData("fr")]
    [InlineData("EN")]
    public async Task Unsupported_term_language_is_rejected(string language)
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() =>
            AddAsync(db, new Term { TermKey = "k", LanguageCode = language, TermText = "t" }));

        SqliteConstraint.AssertViolation(ex, SqliteConstraint.Check);
    }

    [Theory]
    [InlineData("INSERT INTO adm_setting (id, setting_key, setting_value, value_type_code, is_system) VALUES ('00000000-0000-7000-8000-000000000001', 'K', 'v', 'STRING', 2);")]
    [InlineData("INSERT INTO adm_lookup_list (id, list_code, name, is_system) VALUES ('00000000-0000-7000-8000-000000000001', 'L', 'n', -1);")]
    public async Task Boolean_columns_accept_only_0_or_1(string sql)
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => db.ExecuteAsync(sql, Ct));

        SqliteConstraint.AssertViolation(ex, SqliteConstraint.Check);
    }

    [Fact]
    public async Task Lookup_value_is_active_accepts_only_0_or_1()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        const string listId = "00000000-0000-7000-8000-000000000001";
        await db.ExecuteAsync($"INSERT INTO adm_lookup_list (id, list_code, name) VALUES ('{listId}', 'L', 'n');", Ct);

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => db.ExecuteAsync(
            $"INSERT INTO adm_lookup_value (id, lookup_list_id, value_code, name, is_active) VALUES ('00000000-0000-7000-8000-000000000002', '{listId}', 'X', 'X', 5);", Ct));

        SqliteConstraint.AssertViolation(ex, SqliteConstraint.Check);
    }

    [Theory]
    [InlineData("adm_setting", "INSERT INTO adm_setting (id, setting_key, setting_value, value_type_code) VALUES ('short-id', 'K', 'v', 'STRING');")]
    [InlineData("adm_term", "INSERT INTO adm_term (id, term_key, language_code, term_text) VALUES ('short-id', 'k', 'en', 't');")]
    [InlineData("adm_lookup_list", "INSERT INTO adm_lookup_list (id, list_code, name) VALUES ('short-id', 'L', 'n');")]
    public async Task Primary_key_must_be_36_characters(string table, string sql)
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => db.ExecuteAsync(sql, Ct));

        SqliteConstraint.AssertViolation(ex, SqliteConstraint.Check);
        Assert.Equal(0L, (await db.QueryAsync($"SELECT count(*) AS n FROM {table};", Ct))[0]["n"]);
    }

    [Theory]
    [InlineData("INSERT INTO adm_setting (id, setting_key, value_type_code) VALUES ('00000000-0000-7000-8000-000000000001', 'K', 'STRING');")]
    [InlineData("INSERT INTO adm_term (id, term_key, language_code) VALUES ('00000000-0000-7000-8000-000000000001', 'k', 'en');")]
    [InlineData("INSERT INTO adm_lookup_list (id, list_code) VALUES ('00000000-0000-7000-8000-000000000001', 'L');")]
    [InlineData("INSERT INTO adm_lookup_list (id, list_code, name, is_system) VALUES ('00000000-0000-7000-8000-000000000001', 'L', 'n', NULL);")]
    public async Task Required_columns_reject_null(string sql)
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => db.ExecuteAsync(sql, Ct));

        SqliteConstraint.AssertViolation(ex, SqliteConstraint.NotNull);
    }

    // ---------- concurrency (row_version) ----------

    [Fact]
    public async Task Row_version_increments_on_update_and_detects_concurrent_changes()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var setting = new Setting { SettingKey = "PERIOD_LENGTH", SettingValue = "MONTH", ValueTypeCode = SettingValueTypes.Enum };
        await AddAsync(db, setting);

        await using var first = db.NewContext();
        await using var second = db.NewContext();
        var a = await first.Settings.SingleAsync(Ct);
        var b = await second.Settings.SingleAsync(Ct);

        a.SettingValue = "QUARTER";
        await first.SaveChangesAsync(Ct);
        Assert.Equal(2, a.RowVersion);

        b.SettingValue = "YEAR";
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync(Ct));

        await using var read = db.NewContext();
        var stored = await read.Settings.SingleAsync(Ct);
        Assert.Equal("QUARTER", stored.SettingValue);
        Assert.Equal(2, stored.RowVersion);
    }

    private static async Task AddAsync(SchemaTestDatabase db, params object[] entities)
    {
        await using var context = db.NewContext();
        context.AddRange(entities);
        await context.SaveChangesAsync(Ct);
    }
}
