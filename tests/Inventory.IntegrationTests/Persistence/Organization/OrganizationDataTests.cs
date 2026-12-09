using Inventory.Domain.Modules.Administration;
using Inventory.Domain.Modules.Organization;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Persistence.Organization;

/// <summary>
/// Round trips, hierarchy and constraint enforcement for T05–T10 on a real SQLite file.
/// </summary>
public sealed class OrganizationDataTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ---------- round trips and relationships ----------

    [Fact]
    public async Task Level_types_and_rules_round_trip()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var seed = await OrgSeed.CreateAsync(db);

        await using var read = db.NewContext();
        var rule = await read.LevelRules
            .Include(r => r.ParentLevelType)
            .Include(r => r.ChildLevelType)
            .SingleAsync(Ct);
        Assert.Equal("BATTALION", rule.ParentLevelType!.LevelCode);
        Assert.Equal("COMPANY", rule.ChildLevelType!.LevelCode);

        var company = await read.LevelTypes.SingleAsync(l => l.Id == seed.CompanyLevel.Id, Ct);
        Assert.Equal(6, company.RankOrder);
        Assert.Equal("कंपनी", company.NameLocal);
        Assert.True(company.IsActive);
        Assert.Equal(1, company.RowVersion);
    }

    [Fact]
    public async Task Unit_hierarchy_links_child_to_parent_and_level()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var seed = await OrgSeed.CreateAsync(db);

        await using var read = db.NewContext();
        var company = await read.Units
            .Include(u => u.ParentUnit)
            .Include(u => u.LevelType)
            .SingleAsync(u => u.Id == seed.Company.Id, Ct);

        Assert.Equal(seed.Battalion.Id, company.ParentUnitId);
        Assert.Equal("BN", company.ParentUnit!.UnitCode);
        Assert.Equal("COMPANY", company.LevelType!.LevelCode);
        Assert.Equal("A Coy", company.ShortName);

        var root = await read.Units.SingleAsync(u => u.Id == seed.Battalion.Id, Ct);
        Assert.Null(root.ParentUnitId);
    }

    [Fact]
    public async Task Subtree_is_queryable_with_a_recursive_cte()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var seed = await OrgSeed.CreateAsync(db);
        await using (var write = db.NewContext())
        {
            write.Units.Add(new Unit
            {
                LevelTypeId = seed.CompanyLevel.Id, ParentUnitId = seed.Battalion.Id, UnitCode = "B_COY", Name = "Bravo Company",
            });
            await write.SaveChangesAsync(Ct);
        }

        var subtree = await db.QueryAsync(
            $"""
            WITH RECURSIVE tree(id) AS (
                SELECT id FROM org_unit WHERE id = '{Sql(seed.Battalion.Id)}'
                UNION ALL
                SELECT u.id FROM org_unit u JOIN tree t ON u.parent_unit_id = t.id)
            SELECT count(*) AS n FROM tree;
            """, Ct);

        Assert.Equal(3L, subtree.Single()["n"]);
    }

    [Fact]
    public async Task Location_store_and_appointment_relationships_load()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var seed = await OrgSeed.CreateAsync(db);

        await using var read = db.NewContext();
        var store = await read.Stores
            .Include(s => s.Unit)
            .Include(s => s.Location).ThenInclude(l => l!.ResponsibleUnit)
            .Include(s => s.StoreTypeValue)
            .Include(s => s.CustodianAppointment).ThenInclude(a => a!.Unit)
            .SingleAsync(s => s.Id == seed.Store.Id, Ct);

        Assert.Equal("BN", store.Unit!.UnitCode);
        Assert.Equal("HQ_SITE", store.Location!.LocationCode);
        Assert.Equal("BN", store.Location.ResponsibleUnit!.UnitCode);
        Assert.Equal("CENTRAL", store.StoreTypeValue!.ValueCode);
        Assert.Equal("QM", store.CustodianAppointment!.AppointmentCode);
        Assert.Equal("BN", store.CustodianAppointment.Unit!.UnitCode);
    }

    [Fact]
    public async Task Optional_store_and_location_references_may_be_null()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var seed = await OrgSeed.CreateAsync(db);
        var location = new Location { LocationCode = "SITE_2", Name = "Second site" };
        var store = new Store { StoreCode = "A_COY_STORE", Name = "Alpha Coy Store", UnitId = seed.Company.Id, LocationId = location.Id };

        await using (var write = db.NewContext())
        {
            write.Locations.Add(location);
            write.Stores.Add(store);
            await write.SaveChangesAsync(Ct);
        }

        await using var read = db.NewContext();
        var loaded = await read.Stores.SingleAsync(s => s.Id == store.Id, Ct);
        Assert.Null(loaded.StoreTypeValueId);
        Assert.Null(loaded.CustodianAppointmentId);
        Assert.Null((await read.Locations.SingleAsync(l => l.Id == location.Id, Ct)).ResponsibleUnitId);
    }

    [Fact]
    public async Task Update_increments_row_version_and_detects_concurrent_change()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var seed = await OrgSeed.CreateAsync(db);

        await using var first = db.NewContext();
        await using var second = db.NewContext();
        var a = await first.Units.SingleAsync(u => u.Id == seed.Company.Id, Ct);
        var b = await second.Units.SingleAsync(u => u.Id == seed.Company.Id, Ct);

        a.Name = "Alpha Company (renamed)";
        await first.SaveChangesAsync(Ct);
        Assert.Equal(2, a.RowVersion);

        b.IsActive = false;
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync(Ct));
    }

    // ---------- hierarchy integrity ----------

    [Fact]
    public async Task Unknown_parent_unit_is_rejected_by_the_foreign_key()
    {
        // Without triggers, so the foreign key itself is proven.
        using var db = await SchemaTestDatabase.CreateAsync(Ct, withSchemaSql: false);
        var seed = await OrgSeed.CreateAsync(db);

        await using var write = db.NewContext();
        write.Units.Add(new Unit
        {
            LevelTypeId = seed.CompanyLevel.Id, ParentUnitId = Guid.CreateVersion7(), UnitCode = "ORPHAN", Name = "Orphan",
        });

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => write.SaveChangesAsync(Ct));
        SqliteConstraint.AssertViolation(ex, SqliteConstraint.ForeignKey);
    }

    [Fact]
    public async Task Unknown_parent_unit_is_rejected_first_by_the_level_rule_trigger()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var seed = await OrgSeed.CreateAsync(db);

        await using var write = db.NewContext();
        write.Units.Add(new Unit
        {
            LevelTypeId = seed.CompanyLevel.Id, ParentUnitId = Guid.CreateVersion7(), UnitCode = "ORPHAN", Name = "Orphan",
        });

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => write.SaveChangesAsync(Ct));
        SqliteConstraint.AssertTrigger(ex, Inventory.Infrastructure.Persistence.SchemaSql.Messages.UnitLevelRule);
    }

    [Fact]
    public async Task Unknown_level_type_is_rejected()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);

        await using var write = db.NewContext();
        write.Units.Add(new Unit { LevelTypeId = Guid.CreateVersion7(), UnitCode = "X", Name = "X" });

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => write.SaveChangesAsync(Ct));
        SqliteConstraint.AssertViolation(ex, SqliteConstraint.ForeignKey);
    }

    [Fact]
    public async Task Unit_cannot_be_its_own_parent()
    {
        // Without triggers, so the CHECK constraint itself is proven (the level-rule trigger fires first otherwise).
        using var db = await SchemaTestDatabase.CreateAsync(Ct, withSchemaSql: false);
        var seed = await OrgSeed.CreateAsync(db);

        var ex = await Assert.ThrowsAsync<Microsoft.Data.Sqlite.SqliteException>(() =>
            db.ExecuteAsync($"UPDATE org_unit SET parent_unit_id = id WHERE id = '{Sql(seed.Company.Id)}';", Ct));
        SqliteConstraint.AssertViolation(ex, SqliteConstraint.Check);
    }

    [Fact]
    public async Task Level_rule_cannot_link_a_level_to_itself()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var seed = await OrgSeed.CreateAsync(db);

        await using var write = db.NewContext();
        write.LevelRules.Add(new LevelRule { ParentLevelTypeId = seed.CompanyLevel.Id, ChildLevelTypeId = seed.CompanyLevel.Id });

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => write.SaveChangesAsync(Ct));
        SqliteConstraint.AssertViolation(ex, SqliteConstraint.Check);
    }

    [Fact]
    public async Task Level_rule_rejects_unknown_level_type()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var seed = await OrgSeed.CreateAsync(db);

        await using var write = db.NewContext();
        write.LevelRules.Add(new LevelRule { ParentLevelTypeId = seed.BattalionLevel.Id, ChildLevelTypeId = Guid.CreateVersion7() });

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => write.SaveChangesAsync(Ct));
        SqliteConstraint.AssertViolation(ex, SqliteConstraint.ForeignKey);
    }

    [Fact]
    public async Task Duplicate_level_rule_is_rejected_by_the_composite_key()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var seed = await OrgSeed.CreateAsync(db);

        var ex = await Assert.ThrowsAsync<Microsoft.Data.Sqlite.SqliteException>(() => db.ExecuteAsync(
            $"INSERT INTO org_level_rule (parent_level_type_id, child_level_type_id) VALUES ('{Sql(seed.BattalionLevel.Id)}', '{Sql(seed.CompanyLevel.Id)}');",
            Ct));
        SqliteConstraint.AssertViolation(ex, SqliteConstraint.PrimaryKey);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task Rank_order_must_be_positive(int rankOrder)
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);

        await using var write = db.NewContext();
        write.LevelTypes.Add(new LevelType { LevelCode = "BAD", Name = "Bad", RankOrder = rankOrder });

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => write.SaveChangesAsync(Ct));
        SqliteConstraint.AssertViolation(ex, SqliteConstraint.Check);
    }

    // ---------- unique constraints ----------

    [Fact]
    public async Task Level_code_is_unique()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        await OrgSeed.CreateAsync(db);

        await using var write = db.NewContext();
        write.LevelTypes.Add(new LevelType { LevelCode = "COMPANY", Name = "Duplicate", RankOrder = 9 });

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => write.SaveChangesAsync(Ct));
        SqliteConstraint.AssertViolation(ex, SqliteConstraint.Unique);
    }

    [Fact]
    public async Task Unit_code_is_unique_ignoring_case()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var seed = await OrgSeed.CreateAsync(db);

        await using var write = db.NewContext();
        write.Units.Add(new Unit { LevelTypeId = seed.BattalionLevel.Id, UnitCode = "bn", Name = "Duplicate" });

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => write.SaveChangesAsync(Ct));
        SqliteConstraint.AssertViolation(ex, SqliteConstraint.Unique);
    }

    [Fact]
    public async Task Location_code_is_unique_ignoring_case()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        await OrgSeed.CreateAsync(db);

        await using var write = db.NewContext();
        write.Locations.Add(new Location { LocationCode = "hq_site", Name = "Duplicate" });

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => write.SaveChangesAsync(Ct));
        SqliteConstraint.AssertViolation(ex, SqliteConstraint.Unique);
    }

    [Fact]
    public async Task Store_code_is_unique_ignoring_case()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var seed = await OrgSeed.CreateAsync(db);

        await using var write = db.NewContext();
        write.Stores.Add(new Store
        {
            StoreCode = "bn_central", Name = "Duplicate", UnitId = seed.Battalion.Id, LocationId = seed.Location.Id,
        });

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => write.SaveChangesAsync(Ct));
        SqliteConstraint.AssertViolation(ex, SqliteConstraint.Unique);
    }

    [Fact]
    public async Task Appointment_code_is_unique_within_a_unit_but_reusable_across_units()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var seed = await OrgSeed.CreateAsync(db);

        await using (var other = db.NewContext())
        {
            other.Appointments.Add(new Appointment { UnitId = seed.Company.Id, AppointmentCode = "QM", Title = "Company QM" });
            await other.SaveChangesAsync(Ct);
        }

        await using var write = db.NewContext();
        write.Appointments.Add(new Appointment { UnitId = seed.Battalion.Id, AppointmentCode = "QM", Title = "Duplicate" });

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => write.SaveChangesAsync(Ct));
        SqliteConstraint.AssertViolation(ex, SqliteConstraint.Unique);
    }

    // ---------- required references ----------

    [Theory]
    [InlineData("unit_id")]
    [InlineData("location_id")]
    public async Task Store_requires_unit_and_location(string missingColumn)
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var seed = await OrgSeed.CreateAsync(db);
        var unit = missingColumn == "unit_id" ? "NULL" : $"'{Sql(seed.Battalion.Id)}'";
        var location = missingColumn == "location_id" ? "NULL" : $"'{Sql(seed.Location.Id)}'";

        var ex = await Assert.ThrowsAsync<Microsoft.Data.Sqlite.SqliteException>(() => db.ExecuteAsync(
            $"INSERT INTO org_store (id, store_code, name, unit_id, location_id, is_active, row_version) VALUES ('{Sql(Guid.CreateVersion7())}', 'S2', 'S2', {unit}, {location}, 1, 1);",
            Ct));
        SqliteConstraint.AssertViolation(ex, SqliteConstraint.NotNull);
    }

    [Fact]
    public async Task Store_rejects_unknown_location_appointment_and_store_type()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var seed = await OrgSeed.CreateAsync(db);

        foreach (var store in new[]
                 {
                     new Store { StoreCode = "S1", Name = "S", UnitId = seed.Battalion.Id, LocationId = Guid.CreateVersion7() },
                     new Store { StoreCode = "S2", Name = "S", UnitId = seed.Battalion.Id, LocationId = seed.Location.Id, CustodianAppointmentId = Guid.CreateVersion7() },
                     new Store { StoreCode = "S3", Name = "S", UnitId = seed.Battalion.Id, LocationId = seed.Location.Id, StoreTypeValueId = Guid.CreateVersion7() },
                 })
        {
            await using var write = db.NewContext();
            write.Stores.Add(store);
            var ex = await Assert.ThrowsAsync<DbUpdateException>(() => write.SaveChangesAsync(Ct));
            SqliteConstraint.AssertViolation(ex, SqliteConstraint.ForeignKey);
        }
    }

    [Fact]
    public async Task Appointment_rejects_unknown_unit()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);

        await using var write = db.NewContext();
        write.Appointments.Add(new Appointment { UnitId = Guid.CreateVersion7(), AppointmentCode = "CO", Title = "Commanding Officer" });

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => write.SaveChangesAsync(Ct));
        SqliteConstraint.AssertViolation(ex, SqliteConstraint.ForeignKey);
    }

    // ---------- delete restrictions (records are deactivated, never deleted) ----------

    // Each statement deletes a row that the seed references from another table.
    public static TheoryData<string> ReferencedRows => new()
    {
        "DELETE FROM org_level_type WHERE level_code = 'COMPANY';",
        "DELETE FROM org_unit WHERE unit_code = 'BN';",
        "DELETE FROM org_location WHERE location_code = 'HQ_SITE';",
        "DELETE FROM org_appointment WHERE appointment_code = 'QM';",
        "DELETE FROM adm_lookup_value WHERE value_code = 'CENTRAL';",
    };

    [Theory]
    [MemberData(nameof(ReferencedRows))]
    public async Task Referenced_rows_cannot_be_deleted(string deleteSql)
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct, withSchemaSql: false); // FK behaviour only
        await OrgSeed.CreateAsync(db);

        var ex = await Assert.ThrowsAsync<Microsoft.Data.Sqlite.SqliteException>(() => db.ExecuteAsync(deleteSql, Ct));
        SqliteConstraint.AssertViolation(ex, SqliteConstraint.ForeignKeyRestrict);
    }

    [Fact]
    public async Task Unit_referenced_only_by_an_appointment_cannot_be_deleted()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct, withSchemaSql: false); // FK behaviour only
        var seed = await OrgSeed.CreateAsync(db);
        await using (var write = db.NewContext())
        {
            write.Appointments.Add(new Appointment { UnitId = seed.Company.Id, AppointmentCode = "COY_CDR", Title = "Company Commander" });
            await write.SaveChangesAsync(Ct);
        }

        var ex = await Assert.ThrowsAsync<Microsoft.Data.Sqlite.SqliteException>(() =>
            db.ExecuteAsync("DELETE FROM org_unit WHERE unit_code = 'A_COY';", Ct));
        SqliteConstraint.AssertViolation(ex, SqliteConstraint.ForeignKeyRestrict);
    }

    [Fact]
    public async Task Unreferenced_leaf_unit_passes_the_foreign_keys_on_delete()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct, withSchemaSql: false); // FK behaviour only
        await OrgSeed.CreateAsync(db);

        await db.ExecuteAsync("DELETE FROM org_unit WHERE unit_code = 'A_COY';", Ct);

        Assert.Empty(await db.QueryAsync("SELECT id FROM org_unit WHERE unit_code = 'A_COY';", Ct));
    }

    /// <summary>GUIDs are stored by EF Core as upper-case TEXT.</summary>
    private static string Sql(Guid id) => id.ToString().ToUpperInvariant();

    /// <summary>
    /// Battalion → Alpha Company hierarchy with an HQ location, a QM appointment and a central store.
    /// </summary>
    private sealed record OrgSeed(
        LevelType BattalionLevel,
        LevelType CompanyLevel,
        Unit Battalion,
        Unit Company,
        Location Location,
        Appointment Quartermaster,
        Store Store)
    {
        public static async Task<OrgSeed> CreateAsync(SchemaTestDatabase db)
        {
            var battalionLevel = new LevelType { LevelCode = "BATTALION", Name = "Battalion", RankOrder = 5 };
            var companyLevel = new LevelType { LevelCode = "COMPANY", Name = "Company", NameLocal = "कंपनी", RankOrder = 6 };
            var battalion = new Unit { LevelTypeId = battalionLevel.Id, UnitCode = "BN", Name = "Battalion HQ" };
            var company = new Unit
            {
                LevelTypeId = companyLevel.Id, ParentUnitId = battalion.Id, UnitCode = "A_COY", Name = "Alpha Company", ShortName = "A Coy",
            };
            var location = new Location
            {
                LocationCode = "HQ_SITE", Name = "Battalion HQ", Description = "Main site", ResponsibleUnitId = battalion.Id,
            };
            var quartermaster = new Appointment { UnitId = battalion.Id, AppointmentCode = "QM", Title = "Quartermaster" };
            var storeTypes = new LookupList { ListCode = "STORE_TYPE", Name = "Store type" };
            var central = new LookupValue { LookupListId = storeTypes.Id, ValueCode = "CENTRAL", Name = "Central store" };
            var store = new Store
            {
                StoreCode = "BN_CENTRAL",
                Name = "Battalion HQ Central Store",
                UnitId = battalion.Id,
                LocationId = location.Id,
                StoreTypeValueId = central.Id,
                CustodianAppointmentId = quartermaster.Id,
            };

            await using var context = db.NewContext();
            context.LevelTypes.AddRange(battalionLevel, companyLevel);
            context.LevelRules.Add(new LevelRule { ParentLevelTypeId = battalionLevel.Id, ChildLevelTypeId = companyLevel.Id });
            context.Units.AddRange(battalion, company);
            context.Locations.Add(location);
            context.Appointments.Add(quartermaster);
            context.LookupLists.Add(storeTypes);
            context.LookupValues.Add(central);
            context.Stores.Add(store);
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);

            return new OrgSeed(battalionLevel, companyLevel, battalion, company, location, quartermaster, store);
        }
    }
}
