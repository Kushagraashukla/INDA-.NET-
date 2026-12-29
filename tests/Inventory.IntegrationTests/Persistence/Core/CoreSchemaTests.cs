using Inventory.Infrastructure.Persistence;

namespace Inventory.IntegrationTests.Persistence.Core;

/// <summary>
/// Verifies the generated schema of Personnel (T11–T16), Identity (T17–T23) and Inventory
/// (T24–T30) against DATABASE_DESIGN §4.3–§4.5: columns, keys, foreign keys, indexes,
/// triggers and the holding facet expression index.
/// </summary>
public sealed class CoreSchemaTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // name|declared type|NOT NULL|default|primary-key position
    public static TheoryData<string, string[]> ExpectedColumns => new()
    {
        { "per_person", ["id|TEXT|1||1", "personnel_number|TEXT|1||0", "full_name|TEXT|1||0", "full_name_local|TEXT|0||0", "rank_value_id|TEXT|0||0", "category_value_id|TEXT|0||0", "status_code|TEXT|1|ACTIVE|0", "remarks|TEXT|0||0", "row_version|INTEGER|1|1|0"] },
        { "per_posting", ["id|TEXT|1||1", "person_id|TEXT|1||0", "unit_id|TEXT|1||0", "posting_type_code|TEXT|1||0", "from_date|TEXT|1||0", "to_date|TEXT|0||0", "remarks|TEXT|0||0", "row_version|INTEGER|1|1|0"] },
        { "per_team", ["id|TEXT|1||1", "unit_id|TEXT|1||0", "team_code|TEXT|1||0", "name|TEXT|1||0", "leader_person_id|TEXT|0||0", "is_active|INTEGER|1|1|0", "row_version|INTEGER|1|1|0"] },
        { "per_team_member", ["id|TEXT|1||1", "team_id|TEXT|1||0", "person_id|TEXT|1||0", "from_date|TEXT|1||0", "to_date|TEXT|0||0", "row_version|INTEGER|1|1|0"] },
        { "per_appointment_holding", ["id|TEXT|1||1", "appointment_id|TEXT|1||0", "person_id|TEXT|1||0", "from_date|TEXT|1||0", "to_date|TEXT|0||0", "is_acting|INTEGER|1|0|0", "row_version|INTEGER|1|1|0"] },
        { "per_flag", ["id|TEXT|1||1", "person_id|TEXT|1||0", "flag_type_value_id|TEXT|1||0", "reason|TEXT|1||0", "raised_at|TEXT|1||0", "cleared_at|TEXT|0||0", "clearance_remarks|TEXT|0||0", "row_version|INTEGER|1|1|0"] },
        { "idn_user", ["id|TEXT|1||1", "username|TEXT|1||0", "display_name|TEXT|1||0", "password_hash|TEXT|0||0", "person_id|TEXT|0||0", "status_code|TEXT|1|ACTIVE|0", "must_change_password|INTEGER|1|1|0", "failed_login_count|INTEGER|1|0|0", "lockout_until_at|TEXT|0||0", "last_login_at|TEXT|0||0", "password_changed_at|TEXT|0||0", "is_system|INTEGER|1|0|0", "created_at|TEXT|1||0", "row_version|INTEGER|1|1|0"] },
        { "idn_role", ["id|TEXT|1||1", "role_code|TEXT|1||0", "name|TEXT|1||0", "description|TEXT|0||0", "is_system|INTEGER|1|0|0", "is_active|INTEGER|1|1|0", "row_version|INTEGER|1|1|0", "portal_code|TEXT|0||0"] },
        { "idn_permission", ["id|TEXT|1||1", "permission_code|TEXT|1||0", "module_code|TEXT|1||0", "description|TEXT|1||0"] },
        { "idn_role_permission", ["role_id|TEXT|1||1", "permission_id|TEXT|1||2"] },
        { "idn_user_role", ["id|TEXT|1||1", "user_id|TEXT|1||0", "role_id|TEXT|1||0", "scope_unit_id|TEXT|1||0", "include_subunits|INTEGER|1|1|0", "valid_from|TEXT|1||0", "valid_to|TEXT|0||0", "row_version|INTEGER|1|1|0"] },
        { "idn_notification", ["id|TEXT|1||1", "notification_type_code|TEXT|1||0", "severity_code|TEXT|1|INFO|0", "unit_id|TEXT|0||0", "title|TEXT|1||0", "message|TEXT|1||0", "subject_type|TEXT|0||0", "subject_id|TEXT|0||0", "dedupe_key|TEXT|0||0", "created_at|TEXT|1||0", "resolved_at|TEXT|0||0"] },
        { "idn_notification_recipient", ["notification_id|TEXT|1||1", "user_id|TEXT|1||2", "read_at|TEXT|0||0"] },
        { "inv_item_category", ["assignment_mode_code|TEXT|1|EITHER|0", "id|TEXT|1||1", "parent_category_id|TEXT|0||0", "category_code|TEXT|1||0", "name|TEXT|1||0", "name_local|TEXT|0||0", "sort_order|INTEGER|1|0|0", "is_active|INTEGER|1|1|0", "row_version|INTEGER|1|1|0"] },
        { "inv_item_type", ["id|TEXT|1||1", "category_id|TEXT|1||0", "item_code|TEXT|1||0", "nomenclature|TEXT|1||0", "nomenclature_local|TEXT|0||0", "part_number|TEXT|0||0", "tracking_mode_code|TEXT|1||0", "serial_policy|TEXT|1|REQUIRED|0", "is_lot_tracked|INTEGER|1|0|0", "is_consumable|INTEGER|1|0|0", "requires_case_return|INTEGER|1|0|0", "unit_of_measure_value_id|TEXT|1||0", "is_controlled|INTEGER|1|0|0", "is_active|INTEGER|1|1|0", "asset_prefix|TEXT|0||0", "manufacturer|TEXT|0||0", "calibre|TEXT|0||0", "description|TEXT|0||0", "row_version|INTEGER|1|1|0"] },
        { "inv_serialized_item", ["id|TEXT|1||1", "item_type_id|TEXT|1||0", "serial_number|TEXT|1||0", "charge_status_code|TEXT|1|PENDING|0", "serviceability_code|TEXT|1|SERVICEABLE|0", "remarks|TEXT|0||0", "asset_id|TEXT|0||0", "chc_number|TEXT|0||0", "manufacturer_serial|TEXT|0||0", "row_version|INTEGER|1|1|0"] },
        { "inv_item_identifier", ["id|TEXT|1||1", "serialized_item_id|TEXT|1||0", "identifier_type_value_id|TEXT|1||0", "identifier_value|TEXT|1||0", "row_version|INTEGER|1|1|0"] },
        { "inv_item_image", ["id|TEXT|1||1", "item_type_id|TEXT|1||0", "content_type|TEXT|1||0", "content|BLOB|1||0", "source_note|TEXT|1||0", "uploaded_by_user_id|TEXT|1||0", "uploaded_at|TEXT|1||0", "row_version|INTEGER|1|1|0"] },
        { "inv_lot", ["id|TEXT|1||1", "item_type_id|TEXT|1||0", "lot_number|TEXT|1||0", "manufacture_date|TEXT|0||0", "expiry_date|TEXT|0||0", "lot_status_code|TEXT|1|ACTIVE|0", "remarks|TEXT|0||0", "row_version|INTEGER|1|1|0"] },
        { "inv_authorization", ["id|TEXT|1||1", "unit_id|TEXT|1||0", "item_type_id|TEXT|1||0", "authorized_quantity|INTEGER|1||0", "effective_from|TEXT|1||0", "effective_to|TEXT|0||0", "authority_reference|TEXT|0||0", "remarks|TEXT|0||0", "row_version|INTEGER|1|1|0"] },
        { "inv_holding", ["id|TEXT|1||1", "item_type_id|TEXT|1||0", "serialized_item_id|TEXT|0||0", "lot_id|TEXT|0||0", "owner_unit_id|TEXT|1||0", "store_id|TEXT|1||0", "presence_code|TEXT|1||0", "custodian_appointment_id|TEXT|0||0", "custodian_person_id|TEXT|0||0", "assigned_person_id|TEXT|0||0", "assigned_team_id|TEXT|0||0", "quantity|INTEGER|1||0", "last_entry_seq|INTEGER|1||0", "row_version|INTEGER|1|1|0"] },
    };

    // from column|referenced table|on delete
    public static TheoryData<string, string[]> ExpectedForeignKeys => new()
    {
        { "per_person", ["category_value_id|adm_lookup_value|RESTRICT", "rank_value_id|adm_lookup_value|RESTRICT"] },
        { "per_posting", ["person_id|per_person|RESTRICT", "unit_id|org_unit|RESTRICT"] },
        { "per_team", ["leader_person_id|per_person|RESTRICT", "unit_id|org_unit|RESTRICT"] },
        { "per_team_member", ["person_id|per_person|RESTRICT", "team_id|per_team|RESTRICT"] },
        { "per_appointment_holding", ["appointment_id|org_appointment|RESTRICT", "person_id|per_person|RESTRICT"] },
        { "per_flag", ["flag_type_value_id|adm_lookup_value|RESTRICT", "person_id|per_person|RESTRICT"] },
        { "idn_user", ["person_id|per_person|RESTRICT"] },
        { "idn_role", [] },
        { "idn_permission", [] },
        { "idn_role_permission", ["permission_id|idn_permission|CASCADE", "role_id|idn_role|CASCADE"] },
        { "idn_user_role", ["role_id|idn_role|RESTRICT", "scope_unit_id|org_unit|RESTRICT", "user_id|idn_user|RESTRICT"] },
        { "idn_notification", ["unit_id|org_unit|RESTRICT"] },
        { "idn_notification_recipient", ["notification_id|idn_notification|CASCADE", "user_id|idn_user|RESTRICT"] },
        { "inv_item_category", ["parent_category_id|inv_item_category|RESTRICT"] },
        { "inv_item_type", ["category_id|inv_item_category|RESTRICT", "unit_of_measure_value_id|adm_lookup_value|RESTRICT"] },
        { "inv_serialized_item", ["item_type_id|inv_item_type|RESTRICT"] },
        { "inv_item_identifier", ["identifier_type_value_id|adm_lookup_value|RESTRICT", "serialized_item_id|inv_serialized_item|RESTRICT"] },
        { "inv_item_image", ["item_type_id|inv_item_type|RESTRICT", "uploaded_by_user_id|idn_user|RESTRICT"] },
        { "inv_lot", ["item_type_id|inv_item_type|RESTRICT"] },
        { "inv_authorization", ["item_type_id|inv_item_type|RESTRICT", "unit_id|org_unit|RESTRICT"] },
        {
            "inv_holding",
            [
                "assigned_person_id|per_person|RESTRICT", "assigned_team_id|per_team|RESTRICT",
                "custodian_appointment_id|org_appointment|RESTRICT", "custodian_person_id|per_person|RESTRICT",
                "item_type_id|inv_item_type|RESTRICT", "lot_id|inv_lot|RESTRICT", "owner_unit_id|org_unit|RESTRICT",
                "serialized_item_id|inv_serialized_item|RESTRICT", "store_id|org_store|RESTRICT",
            ]
        },
    };

    // table|index|unique|partial|columns (expression columns are reported by SQLite as empty names)
    public static TheoryData<string, string[]> ExpectedIndexes => new()
    {
        { "per_person", ["ix_per_person_full_name|0|0|full_name", "ux_per_person_personnel_number|1|0|personnel_number"] },
        { "per_posting", ["ix_per_posting_person_id_from_date|0|0|person_id,from_date", "ix_per_posting_unit_id_to_date|0|0|unit_id,to_date"] },
        { "per_team", ["ux_per_team_unit_id_team_code|1|0|unit_id,team_code"] },
        { "per_team_member", ["ix_per_team_member_person_id|0|0|person_id", "ux_per_team_member_team_id_person_id_from_date|1|0|team_id,person_id,from_date"] },
        { "per_appointment_holding", ["ix_per_appointment_holding_appointment_id_from_date|0|0|appointment_id,from_date", "ix_per_appointment_holding_person_id|0|0|person_id"] },
        { "per_flag", ["ix_per_flag_person_id_open|0|1|person_id"] },
        { "idn_user", ["ux_idn_user_is_system|1|1|is_system", "ux_idn_user_person_id|1|1|person_id", "ux_idn_user_username|1|0|username"] },
        { "idn_role", ["ux_idn_role_role_code|1|0|role_code"] },
        { "idn_permission", ["ux_idn_permission_permission_code|1|0|permission_code"] },
        { "idn_role_permission", [] },
        { "idn_user_role", ["ix_idn_user_role_user_id|0|0|user_id", "ux_idn_user_role_user_id_role_id_scope_unit_id_valid_from|1|0|user_id,role_id,scope_unit_id,valid_from"] },
        { "idn_notification", ["ix_idn_notification_created_at|0|0|created_at", "ux_idn_notification_dedupe_key|1|1|dedupe_key"] },
        { "idn_notification_recipient", ["ix_idn_notification_recipient_user_id_read_at|0|0|user_id,read_at"] },
        { "inv_item_category", ["ix_inv_item_category_parent_category_id|0|0|parent_category_id", "ux_inv_item_category_category_code|1|0|category_code"] },
        { "inv_item_type", ["ux_inv_item_type_item_code|1|0|item_code", "ux_inv_item_type_asset_prefix|1|1|asset_prefix"] },
        { "inv_serialized_item", ["ix_inv_serialized_item_charge_status_code|0|0|charge_status_code", "ix_inv_serialized_item_serviceability_code|0|0|serviceability_code", "ux_inv_serialized_item_item_type_id_serial_number|1|0|item_type_id,serial_number", "ux_inv_serialized_item_asset_id|1|1|asset_id", "ux_inv_serialized_item_item_type_id_chc_number|1|1|item_type_id,chc_number"] },
        { "inv_item_identifier", ["ux_inv_item_identifier_identifier_type_value_id_identifier_value|1|0|identifier_type_value_id,identifier_value", "ux_inv_item_identifier_serialized_item_id_identifier_type_value_id|1|0|serialized_item_id,identifier_type_value_id"] },
        { "inv_item_image", ["ux_inv_item_image_item_type_id|1|0|item_type_id"] },
        { "inv_lot", ["ix_inv_lot_expiry_date|0|0|expiry_date", "ux_inv_lot_item_type_id_lot_number|1|0|item_type_id,lot_number"] },
        { "inv_authorization", ["ux_inv_authorization_unit_id_item_type_id_effective_from|1|0|unit_id,item_type_id,effective_from"] },
        {
            "inv_holding",
            [
                "ix_inv_holding_assigned_person_id|0|0|assigned_person_id", "ix_inv_holding_assigned_team_id|0|0|assigned_team_id",
                "ix_inv_holding_lot_id|0|0|lot_id", "ix_inv_holding_owner_unit_id|0|0|owner_unit_id",
                "ix_inv_holding_store_id_presence_code|0|0|store_id,presence_code",
                "ux_inv_holding_facets|1|1|item_type_id,,owner_unit_id,store_id,presence_code,,,,",
                "ux_inv_holding_serialized_item_id|1|1|serialized_item_id",
            ]
        },
    };

    [Fact]
    public async Task All_core_module_tables_are_created()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);

        var tables = (await db.QueryAsync("SELECT name FROM sqlite_master WHERE type = 'table' AND (name LIKE 'per\\_%' ESCAPE '\\' OR name LIKE 'idn\\_%' ESCAPE '\\' OR name LIKE 'inv\\_%' ESCAPE '\\') ORDER BY name;", Ct))
            .Select(r => (string)r["name"]!)
            .ToList();

        Assert.Equal(ExpectedColumns.Select(r => r.Data.Item1).Order(StringComparer.Ordinal).ToList(), tables);
    }

    [Fact]
    public async Task Whole_model_has_the_ninety_tables_of_the_thirteen_modules()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);

        var count = (await db.QueryAsync("SELECT count(*) AS n FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite\\_%' ESCAPE '\\' AND name NOT LIKE '\\_\\_EF%' ESCAPE '\\';", Ct)).Single()["n"];

        Assert.Equal(114L, count);
    }

    [Theory]
    [MemberData(nameof(ExpectedColumns))]
    public async Task Columns_match_the_approved_design(string table, string[] expected)
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);

        var actual = (await db.QueryAsync($"PRAGMA table_info('{table}');", Ct))
            .Select(r => $"{r["name"]}|{r["type"]}|{r["notnull"]}|{r["dflt_value"]?.ToString()?.Trim('\'')}|{r["pk"]}")
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal(expected.Order(StringComparer.Ordinal).ToList(), actual);
    }

    [Theory]
    [MemberData(nameof(ExpectedForeignKeys))]
    public async Task Foreign_keys_match_the_approved_design(string table, string[] expected)
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);

        var actual = (await db.QueryAsync($"PRAGMA foreign_key_list('{table}');", Ct))
            .Select(r => $"{r["from"]}|{r["table"]}|{r["on_delete"]}")
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal(expected.Order(StringComparer.Ordinal).ToList(), actual);
    }

    [Theory]
    [MemberData(nameof(ExpectedIndexes))]
    public async Task Indexes_match_the_approved_design_and_nothing_else_exists(string table, string[] expected)
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);

        var actual = new List<string>();
        foreach (var index in (await db.QueryAsync($"PRAGMA index_list('{table}');", Ct))
                     .Where(r => !((string)r["name"]!).StartsWith("sqlite_autoindex_", StringComparison.Ordinal)))
        {
            var name = (string)index["name"]!;
            var columns = (await db.QueryAsync($"PRAGMA index_info('{name}');", Ct))
                .OrderBy(r => (long)r["seqno"]!)
                .Select(r => r["name"] as string ?? string.Empty);
            actual.Add($"{name}|{index["unique"]}|{index["partial"]}|{string.Join(",", columns)}");
        }

        Assert.Equal(expected.Order(StringComparer.Ordinal).ToList(), actual.Order(StringComparer.Ordinal).ToList());
    }

    [Theory]
    [InlineData("per_person", "personnel_number")]
    [InlineData("idn_user", "username")]
    [InlineData("inv_item_type", "item_code")]
    [InlineData("inv_serialized_item", "serial_number")]
    [InlineData("inv_item_identifier", "identifier_value")]
    [InlineData("inv_lot", "lot_number")]
    public async Task User_typed_identifiers_are_case_insensitive(string table, string column)
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);

        var sql = (string)(await db.QueryAsync($"SELECT sql FROM sqlite_master WHERE name = '{table}';", Ct)).Single()["sql"]!;

        Assert.Contains($"\"{column}\" TEXT COLLATE NOCASE NOT NULL", sql, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Every_prepared_trigger_exists()
    {
        using var db = await SchemaTestDatabase.CreateAsync(Ct);

        var triggers = (await db.QueryAsync("SELECT name FROM sqlite_master WHERE type = 'trigger' ORDER BY name;", Ct))
            .Select(r => (string)r["name"]!)
            .ToList();

        Assert.Equal(SchemaSql.Triggers.Select(t => t.Name).Order(StringComparer.Ordinal).ToList(), triggers);
    }
}
