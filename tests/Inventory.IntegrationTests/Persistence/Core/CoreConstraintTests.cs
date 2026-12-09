using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Organization;
using Inventory.Domain.Modules.Personnel;
using Inventory.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Persistence.Core;

/// <summary>
/// Database-level rules of the core modules on a real SQLite file: CHECK, UNIQUE (plain, partial
/// and expression), CASCADE junctions and the prepared triggers. These hold even if application
/// validation is bypassed.
/// </summary>
public sealed class CoreConstraintTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DateOnly Day(int day) => new(2026, 1, day);

    private static async Task<Exception> SaveFailsAsync(SchemaTestDatabase db, params object[] entities)
    {
        await using var context = db.NewContext();
        context.AddRange(entities);
        return await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync(Ct));
    }

    private static async Task SaveAsync(SchemaTestDatabase db, params object[] entities)
    {
        await using var context = db.NewContext();
        context.AddRange(entities);
        await context.SaveChangesAsync(Ct);
    }

    // ---------- Organization triggers ----------

    [Fact]
    public async Task Unit_level_combination_must_be_allowed_by_a_level_rule()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var w = await CoreWorld.CreateAsync(db);

        // Platoon directly under Battalion is not configured.
        var ex = await SaveFailsAsync(db, new Unit { LevelTypeId = w.PlatoonLevel.Id, ParentUnitId = w.Battalion.Id, UnitCode = "PL", Name = "Platoon" });
        SqliteConstraint.AssertTrigger(ex, SchemaSql.Messages.UnitLevelRule);

        await SaveAsync(db, new Unit { LevelTypeId = w.PlatoonLevel.Id, ParentUnitId = w.AlphaCompany.Id, UnitCode = "PL1", Name = "1 Platoon" });
    }

    [Fact]
    public async Task Changing_a_units_level_is_rejected_when_its_children_no_longer_fit()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var w = await CoreWorld.CreateAsync(db);
        await SaveAsync(db, new Unit { LevelTypeId = w.PlatoonLevel.Id, ParentUnitId = w.AlphaCompany.Id, UnitCode = "PL1", Name = "1 Platoon" });

        // Alpha Company (child of Battalion) becoming a Platoon breaks Battalion → Platoon and Platoon → Platoon.
        var ex = await Assert.ThrowsAsync<SqliteException>(() => db.ExecuteAsync(
            $"UPDATE org_unit SET level_type_id = '{Sql(w.PlatoonLevel.Id)}' WHERE unit_code = 'A_COY';", Ct));
        SqliteConstraint.AssertTrigger(ex, SchemaSql.Messages.UnitLevelRule);
    }

    // ---------- Personnel ----------

    [Fact]
    public async Task Only_one_open_posted_posting_per_person_but_attachments_may_overlap()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var w = await CoreWorld.CreateAsync(db);
        await SaveAsync(db,
            new Posting { PersonId = w.Rifleman.Id, UnitId = w.AlphaCompany.Id, PostingTypeCode = PostingTypes.Posted, FromDate = Day(1) },
            new Posting { PersonId = w.Rifleman.Id, UnitId = w.BravoCompany.Id, PostingTypeCode = PostingTypes.Attached, FromDate = Day(2) });

        var ex = await SaveFailsAsync(db, new Posting { PersonId = w.Rifleman.Id, UnitId = w.BravoCompany.Id, PostingTypeCode = PostingTypes.Posted, FromDate = Day(3) });
        SqliteConstraint.AssertTrigger(ex, SchemaSql.Messages.PostingSingleOpen);

        // A closed POSTED row is history and does not block a new posting.
        await SaveAsync(db, new Posting { PersonId = w.Signaller.Id, UnitId = w.AlphaCompany.Id, PostingTypeCode = PostingTypes.Posted, FromDate = Day(1), ToDate = Day(5) });
        await SaveAsync(db, new Posting { PersonId = w.Signaller.Id, UnitId = w.BravoCompany.Id, PostingTypeCode = PostingTypes.Posted, FromDate = Day(6) });
    }

    [Fact]
    public async Task Reopening_an_ended_posting_is_rejected_while_another_is_open()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var w = await CoreWorld.CreateAsync(db);
        var ended = new Posting { PersonId = w.Rifleman.Id, UnitId = w.AlphaCompany.Id, PostingTypeCode = PostingTypes.Posted, FromDate = Day(1), ToDate = Day(5) };
        await SaveAsync(db, ended, new Posting { PersonId = w.Rifleman.Id, UnitId = w.BravoCompany.Id, PostingTypeCode = PostingTypes.Posted, FromDate = Day(6) });

        var ex = await Assert.ThrowsAsync<SqliteException>(() => db.ExecuteAsync($"UPDATE per_posting SET to_date = NULL WHERE id = '{Sql(ended.Id)}';", Ct));
        SqliteConstraint.AssertTrigger(ex, SchemaSql.Messages.PostingSingleOpen);
    }

    [Fact]
    public async Task Period_end_cannot_precede_its_start()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var w = await CoreWorld.CreateAsync(db);

        var ex = await SaveFailsAsync(db, new Posting { PersonId = w.Rifleman.Id, UnitId = w.AlphaCompany.Id, PostingTypeCode = PostingTypes.Attached, FromDate = Day(5), ToDate = Day(4) });
        SqliteConstraint.AssertViolation(ex, SqliteConstraint.Check);
    }

    [Fact]
    public async Task One_open_substantive_holder_per_appointment_but_an_acting_holder_is_allowed()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var w = await CoreWorld.CreateAsync(db);
        await SaveAsync(db,
            new AppointmentHolding { AppointmentId = w.Quartermaster.Id, PersonId = w.Rifleman.Id, FromDate = Day(1) },
            new AppointmentHolding { AppointmentId = w.Quartermaster.Id, PersonId = w.Signaller.Id, FromDate = Day(2), IsActing = true });

        var ex = await SaveFailsAsync(db, new AppointmentHolding { AppointmentId = w.Quartermaster.Id, PersonId = w.Signaller.Id, FromDate = Day(3) });
        SqliteConstraint.AssertTrigger(ex, SchemaSql.Messages.AppointmentSingleSubstantive);
    }

    [Fact]
    public async Task Cleared_flag_needs_clearance_remarks_and_cannot_clear_before_it_was_raised()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var w = await CoreWorld.CreateAsync(db);
        var raised = new DateTime(2026, 1, 10, 8, 0, 0, DateTimeKind.Utc);

        SqliteConstraint.AssertViolation(
            await SaveFailsAsync(db, new PersonnelFlag { PersonId = w.Rifleman.Id, FlagTypeValueId = w.FlagType.Id, Reason = "Missing items", RaisedAt = raised, ClearedAt = raised.AddDays(1) }),
            SqliteConstraint.Check);
        SqliteConstraint.AssertViolation(
            await SaveFailsAsync(db, new PersonnelFlag { PersonId = w.Rifleman.Id, FlagTypeValueId = w.FlagType.Id, Reason = "Missing items", RaisedAt = raised, ClearedAt = raised.AddDays(-1), ClearanceRemarks = "Found" }),
            SqliteConstraint.Check);
    }

    [Fact]
    public async Task Utc_timestamps_are_stored_as_fixed_width_iso_text_and_round_trip()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var w = await CoreWorld.CreateAsync(db);
        var raised = new DateTime(2026, 1, 10, 8, 5, 3, DateTimeKind.Utc).AddTicks(1234567);
        var flag = new PersonnelFlag { PersonId = w.Rifleman.Id, FlagTypeValueId = w.FlagType.Id, Reason = "Missing items", RaisedAt = raised };
        await SaveAsync(db, flag);

        var stored = (await db.QueryAsync("SELECT raised_at FROM per_flag;", Ct)).Single()["raised_at"];
        Assert.Equal("2026-01-10T08:05:03.1234567Z", stored);

        await using var read = db.NewContext();
        var loaded = await read.PersonnelFlags.SingleAsync(Ct);
        Assert.Equal(raised, loaded.RaisedAt);
        Assert.Equal(DateTimeKind.Utc, loaded.RaisedAt.Kind);
    }

    [Fact]
    public async Task Personnel_number_is_unique_ignoring_case()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        await CoreWorld.CreateAsync(db);

        SqliteConstraint.AssertViolation(await SaveFailsAsync(db, new Person { PersonnelNumber = "p-001", FullName = "Duplicate" }), SqliteConstraint.Unique);
    }

    // ---------- Identity ----------

    [Fact]
    public async Task Only_the_system_actor_may_have_no_password_and_there_is_only_one()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var now = DateTime.UtcNow;
        await SaveAsync(db, new User { Username = User.SystemUsername, DisplayName = "System", IsSystem = true, StatusCode = UserStatuses.Disabled, CreatedAt = now });

        SqliteConstraint.AssertViolation(await SaveFailsAsync(db, new User { Username = "nopassword", DisplayName = "X", CreatedAt = now }), SqliteConstraint.Check);
        SqliteConstraint.AssertViolation(await SaveFailsAsync(db, new User { Username = "system2", DisplayName = "X", IsSystem = true, CreatedAt = now }), SqliteConstraint.Unique);
    }

    [Fact]
    public async Task Username_is_unique_ignoring_case_and_a_person_has_at_most_one_user()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var w = await CoreWorld.CreateAsync(db);
        var now = DateTime.UtcNow;
        await SaveAsync(db,
            new User { Username = "Clerk", DisplayName = "Clerk", PasswordHash = "h", PersonId = w.Rifleman.Id, CreatedAt = now },
            new User { Username = "other", DisplayName = "Other", PasswordHash = "h", CreatedAt = now },
            new User { Username = "another", DisplayName = "Another", PasswordHash = "h", CreatedAt = now });

        SqliteConstraint.AssertViolation(await SaveFailsAsync(db, new User { Username = "CLERK", DisplayName = "X", PasswordHash = "h", CreatedAt = now }), SqliteConstraint.Unique);
        SqliteConstraint.AssertViolation(await SaveFailsAsync(db, new User { Username = "x2", DisplayName = "X", PasswordHash = "h", PersonId = w.Rifleman.Id, CreatedAt = now }), SqliteConstraint.Unique);
    }

    [Fact]
    public async Task Failed_login_count_cannot_be_negative_and_status_is_a_fixed_code()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var now = DateTime.UtcNow;

        SqliteConstraint.AssertViolation(await SaveFailsAsync(db, new User { Username = "a", DisplayName = "A", PasswordHash = "h", FailedLoginCount = -1, CreatedAt = now }), SqliteConstraint.Check);
        SqliteConstraint.AssertViolation(await SaveFailsAsync(db, new User { Username = "b", DisplayName = "B", PasswordHash = "h", StatusCode = "LOCKED", CreatedAt = now }), SqliteConstraint.Check);
    }

    [Fact]
    public async Task Role_permission_links_cascade_with_the_role_but_grants_restrict_deletion()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct, withSchemaSql: false); // FK behaviour; no-delete triggers tested separately
        var w = await CoreWorld.CreateAsync(db);
        var role = new Role { RoleCode = "CLERK", Name = "Clerk" };
        var permission = new Permission { PermissionCode = "inv.stock.view", ModuleCode = ModuleCodes.Inventory, Description = "View" };
        var user = new User { Username = "u", DisplayName = "U", PasswordHash = "h", CreatedAt = DateTime.UtcNow };
        await SaveAsync(db, role, permission, user, new RolePermission { RoleId = role.Id, PermissionId = permission.Id });

        await db.ExecuteAsync($"DELETE FROM idn_role WHERE id = '{Sql(role.Id)}';", Ct);
        Assert.Empty(await db.QueryAsync("SELECT * FROM idn_role_permission;", Ct));

        var granted = new Role { RoleCode = "ADMIN", Name = "Admin" };
        await SaveAsync(db, granted, new UserRole { UserId = user.Id, RoleId = granted.Id, ScopeUnitId = w.Battalion.Id, ValidFrom = Day(1) });
        var ex = await Assert.ThrowsAsync<SqliteException>(() => db.ExecuteAsync($"DELETE FROM idn_role WHERE id = '{Sql(granted.Id)}';", Ct));
        SqliteConstraint.AssertViolation(ex, SqliteConstraint.ForeignKeyRestrict);
    }

    [Fact]
    public async Task Permission_module_must_be_one_of_the_twelve_modules()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);

        SqliteConstraint.AssertViolation(
            await SaveFailsAsync(db, new Permission { PermissionCode = "x.y", ModuleCode = "SALES", Description = "Not a module" }),
            SqliteConstraint.Check);
    }

    [Fact]
    public async Task Notification_subject_is_all_or_nothing_dedupe_key_is_unique_and_recipients_cascade()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var now = DateTime.UtcNow;
        var user = new User { Username = "u", DisplayName = "U", PasswordHash = "h", CreatedAt = now };
        var first = new Notification { NotificationTypeCode = NotificationTypes.General, Title = "T", Message = "M", DedupeKey = "K1", CreatedAt = now };
        await SaveAsync(db, user, first,
            new Notification { NotificationTypeCode = NotificationTypes.General, Title = "T", Message = "M", CreatedAt = now },
            new Notification { NotificationTypeCode = NotificationTypes.General, Title = "T", Message = "M", CreatedAt = now },
            new NotificationRecipient { NotificationId = first.Id, UserId = user.Id });

        SqliteConstraint.AssertViolation(await SaveFailsAsync(db, new Notification { NotificationTypeCode = NotificationTypes.General, Title = "T", Message = "M", SubjectType = "asg_assignment", CreatedAt = now }), SqliteConstraint.Check);
        SqliteConstraint.AssertViolation(await SaveFailsAsync(db, new Notification { NotificationTypeCode = NotificationTypes.General, Title = "T", Message = "M", DedupeKey = "K1", CreatedAt = now }), SqliteConstraint.Unique);

        await db.ExecuteAsync($"DELETE FROM idn_notification WHERE id = '{Sql(first.Id)}';", Ct);
        Assert.Empty(await db.QueryAsync("SELECT * FROM idn_notification_recipient;", Ct));
    }

    // ---------- Inventory ----------

    [Theory]
    [InlineData(TrackingModes.Serialized, true, false, false)]
    [InlineData(TrackingModes.Serialized, false, true, false)]
    [InlineData(TrackingModes.Quantity, false, false, true)]
    [InlineData("BULK", false, false, false)]
    public async Task Item_type_tracking_flags_must_be_consistent(string mode, bool lotTracked, bool consumable, bool caseReturn)
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var w = await CoreWorld.CreateAsync(db);

        var ex = await SaveFailsAsync(db, new ItemType
        {
            CategoryId = w.Arms.Id, ItemCode = "BAD", Nomenclature = "Bad", TrackingModeCode = mode,
            IsLotTracked = lotTracked, IsConsumable = consumable, RequiresCaseReturn = caseReturn, UnitOfMeasureValueId = w.Each.Id,
        });
        SqliteConstraint.AssertViolation(ex, SqliteConstraint.Check);
    }

    [Fact]
    public async Task Serial_numbers_exist_only_for_serialized_types_and_are_unique_per_type_ignoring_case()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var w = await CoreWorld.CreateAsync(db);
        await SaveAsync(db, new SerializedItem { ItemTypeId = w.Rifle.Id, SerialNumber = "AB123" });

        SqliteConstraint.AssertTrigger(await SaveFailsAsync(db, new SerializedItem { ItemTypeId = w.Helmet.Id, SerialNumber = "H1" }), SchemaSql.Messages.SerializedItemType);
        SqliteConstraint.AssertViolation(await SaveFailsAsync(db, new SerializedItem { ItemTypeId = w.Rifle.Id, SerialNumber = "ab123" }), SqliteConstraint.Unique);
    }

    [Fact]
    public async Task Identifier_values_are_unique_per_identifier_type()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var w = await CoreWorld.CreateAsync(db);
        var first = new SerializedItem { ItemTypeId = w.Rifle.Id, SerialNumber = "R1" };
        var second = new SerializedItem { ItemTypeId = w.Rifle.Id, SerialNumber = "R2" };
        await SaveAsync(db, first, second, new ItemIdentifier { SerializedItemId = first.Id, IdentifierTypeValueId = w.Chassis.Id, IdentifierValue = "CH-9" });

        SqliteConstraint.AssertViolation(await SaveFailsAsync(db, new ItemIdentifier { SerializedItemId = second.Id, IdentifierTypeValueId = w.Chassis.Id, IdentifierValue = "ch-9" }), SqliteConstraint.Unique);
        SqliteConstraint.AssertViolation(await SaveFailsAsync(db, new ItemIdentifier { SerializedItemId = first.Id, IdentifierTypeValueId = w.Chassis.Id, IdentifierValue = "CH-10" }), SqliteConstraint.Unique);
    }

    [Fact]
    public async Task Lots_exist_only_for_lot_tracked_types_and_expire_after_manufacture()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var w = await CoreWorld.CreateAsync(db);

        SqliteConstraint.AssertTrigger(await SaveFailsAsync(db, new Lot { ItemTypeId = w.Helmet.Id, LotNumber = "L1" }), SchemaSql.Messages.LotItemType);
        SqliteConstraint.AssertViolation(
            await SaveFailsAsync(db, new Lot { ItemTypeId = w.Cartridge.Id, LotNumber = "L1", ManufactureDate = Day(10), ExpiryDate = Day(9) }),
            SqliteConstraint.Check);
        await SaveAsync(db, new Lot { ItemTypeId = w.Cartridge.Id, LotNumber = "L1", ManufactureDate = Day(1), ExpiryDate = Day(9) });
        SqliteConstraint.AssertViolation(await SaveFailsAsync(db, new Lot { ItemTypeId = w.Cartridge.Id, LotNumber = "l1" }), SqliteConstraint.Unique);
    }

    [Fact]
    public async Task Authorization_periods_for_one_unit_and_item_type_cannot_overlap()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var w = await CoreWorld.CreateAsync(db);
        await SaveAsync(db, new ItemAuthorization { UnitId = w.AlphaCompany.Id, ItemTypeId = w.Rifle.Id, AuthorizedQuantity = 10, EffectiveFrom = Day(1), EffectiveTo = Day(10) });

        SqliteConstraint.AssertTrigger(
            await SaveFailsAsync(db, new ItemAuthorization { UnitId = w.AlphaCompany.Id, ItemTypeId = w.Rifle.Id, AuthorizedQuantity = 12, EffectiveFrom = Day(10) }),
            SchemaSql.Messages.AuthorizationOverlap);

        // Adjacent period, another unit and another item type are all fine.
        await SaveAsync(db,
            new ItemAuthorization { UnitId = w.AlphaCompany.Id, ItemTypeId = w.Rifle.Id, AuthorizedQuantity = 12, EffectiveFrom = Day(11) },
            new ItemAuthorization { UnitId = w.BravoCompany.Id, ItemTypeId = w.Rifle.Id, AuthorizedQuantity = 8, EffectiveFrom = Day(1) },
            new ItemAuthorization { UnitId = w.AlphaCompany.Id, ItemTypeId = w.Helmet.Id, AuthorizedQuantity = 8, EffectiveFrom = Day(1) });
        SqliteConstraint.AssertViolation(
            await SaveFailsAsync(db, new ItemAuthorization { UnitId = w.BravoCompany.Id, ItemTypeId = w.Helmet.Id, AuthorizedQuantity = -1, EffectiveFrom = Day(1) }),
            SqliteConstraint.Check);
    }

    [Fact]
    public async Task A_serialized_item_can_never_be_held_in_two_places()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var w = await CoreWorld.CreateAsync(db);
        var rifle = new SerializedItem { ItemTypeId = w.Rifle.Id, SerialNumber = "R1", ChargeStatusCode = ChargeStatuses.OnCharge };
        await SaveAsync(db, rifle, Holding(w, w.Rifle.Id, serializedItemId: rifle.Id));

        var ex = await SaveFailsAsync(db, Holding(w, w.Rifle.Id, serializedItemId: rifle.Id, presence: HoldingPresences.OutOnDuty, assignedPersonId: w.Rifleman.Id));
        SqliteConstraint.AssertViolation(ex, SqliteConstraint.Unique);
    }

    [Fact]
    public async Task Quantity_rows_are_unique_per_facet_combination_including_empty_facets()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var w = await CoreWorld.CreateAsync(db);
        await SaveAsync(db, Holding(w, w.Helmet.Id, quantity: 5));

        SqliteConstraint.AssertViolation(await SaveFailsAsync(db, Holding(w, w.Helmet.Id, quantity: 3)), SqliteConstraint.Unique);

        // A different facet value (assignment) is a different row.
        await SaveAsync(db, Holding(w, w.Helmet.Id, quantity: 3, presence: HoldingPresences.OutOnDuty, assignedPersonId: w.Rifleman.Id));
    }

    public static TheoryData<string> InvalidHoldings => new()
    {
        "no custodian",
        "two custodians",
        "two assignees",
        "zero quantity",
        "serialized quantity 2",
        "unknown presence",
    };

    [Theory]
    [MemberData(nameof(InvalidHoldings))]
    public async Task Holding_row_rules_are_enforced_by_check_constraints(string violation)
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);
        var w = await CoreWorld.CreateAsync(db);
        var rifle = new SerializedItem { ItemTypeId = w.Rifle.Id, SerialNumber = "R1" };
        await SaveAsync(db, rifle);

        var holding = violation == "serialized quantity 2"
            ? Holding(w, w.Rifle.Id, serializedItemId: rifle.Id, quantity: 2)
            : Holding(w, w.Helmet.Id, quantity: 1);
        switch (violation)
        {
            case "no custodian": holding.CustodianAppointmentId = null; break;
            case "two custodians": holding.CustodianPersonId = w.Signaller.Id; break;
            case "two assignees": holding.AssignedPersonId = w.Rifleman.Id; holding.AssignedTeamId = await NewTeamAsync(db, w); break;
            case "zero quantity": holding.Quantity = 0; break;
            case "unknown presence": holding.PresenceCode = "LOST"; break;
        }

        Assert.NotEmpty(holding.GetFacetRuleViolations());
        SqliteConstraint.AssertViolation(await SaveFailsAsync(db, holding), SqliteConstraint.Check);
    }

    private static async Task<Guid> NewTeamAsync(SchemaTestDatabase db, CoreWorld w)
    {
        var team = new Team { UnitId = w.AlphaCompany.Id, TeamCode = "T1", Name = "Team 1" };
        await SaveAsync(db, team);
        return team.Id;
    }

    private static Holding Holding(
        CoreWorld w,
        Guid itemTypeId,
        Guid? serializedItemId = null,
        int quantity = 1,
        string presence = HoldingPresences.InStore,
        Guid? assignedPersonId = null) => new()
    {
        ItemTypeId = itemTypeId,
        SerializedItemId = serializedItemId,
        OwnerUnitId = w.Battalion.Id,
        StoreId = w.Store.Id,
        PresenceCode = presence,
        CustodianAppointmentId = w.Quartermaster.Id,
        AssignedPersonId = assignedPersonId,
        Quantity = quantity,
        LastEntrySeq = 1,
    };

    /// <summary>GUIDs are stored by EF Core as upper-case TEXT.</summary>
    private static string Sql(Guid id) => id.ToString().ToUpperInvariant();
}
