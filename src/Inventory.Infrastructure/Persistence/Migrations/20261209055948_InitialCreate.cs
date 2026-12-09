using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "adm_lookup_list",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    list_code = table.Column<string>(type: "TEXT", nullable: false),
                    name = table.Column<string>(type: "TEXT", nullable: false),
                    description = table.Column<string>(type: "TEXT", nullable: true),
                    is_system = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_adm_lookup_list", x => x.id);
                    table.CheckConstraint("ck_adm_lookup_list_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_adm_lookup_list_is_system", "is_system IN (0,1)");
                });

            migrationBuilder.CreateTable(
                name: "adm_setting",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    setting_key = table.Column<string>(type: "TEXT", nullable: false),
                    setting_value = table.Column<string>(type: "TEXT", nullable: false),
                    value_type_code = table.Column<string>(type: "TEXT", nullable: false),
                    description = table.Column<string>(type: "TEXT", nullable: true),
                    is_system = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_adm_setting", x => x.id);
                    table.CheckConstraint("ck_adm_setting_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_adm_setting_is_system", "is_system IN (0,1)");
                    table.CheckConstraint("ck_adm_setting_setting_key", "setting_key GLOB '[A-Z]*'");
                    table.CheckConstraint("ck_adm_setting_value_type_code", "value_type_code IN ('STRING','INTEGER','BOOLEAN','DATE','TIME','ENUM')");
                });

            migrationBuilder.CreateTable(
                name: "adm_term",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    term_key = table.Column<string>(type: "TEXT", nullable: false),
                    language_code = table.Column<string>(type: "TEXT", nullable: false),
                    term_text = table.Column<string>(type: "TEXT", nullable: false),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_adm_term", x => x.id);
                    table.CheckConstraint("ck_adm_term_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_adm_term_language_code", "language_code IN ('en','hi')");
                });

            migrationBuilder.CreateTable(
                name: "aud_entry",
                columns: table => new
                {
                    entry_id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    occurred_at = table.Column<string>(type: "TEXT", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    actor_username = table.Column<string>(type: "TEXT", nullable: false),
                    acting_appointment_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    correlation_id = table.Column<string>(type: "TEXT", nullable: false),
                    action_code = table.Column<string>(type: "TEXT", nullable: false),
                    table_name = table.Column<string>(type: "TEXT", nullable: false),
                    record_id = table.Column<string>(type: "TEXT", nullable: false),
                    changes_json = table.Column<string>(type: "TEXT", nullable: false),
                    reason = table.Column<string>(type: "TEXT", nullable: true),
                    previous_hash = table.Column<string>(type: "TEXT", nullable: true),
                    entry_hash = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_aud_entry", x => x.entry_id);
                    table.CheckConstraint("ck_aud_entry_action_code", "action_code IN ('INSERT','UPDATE','DELETE')");
                    table.CheckConstraint("ck_aud_entry_changes_json", "json_valid(changes_json)");
                });

            migrationBuilder.CreateTable(
                name: "aud_security_event",
                columns: table => new
                {
                    event_id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    occurred_at = table.Column<string>(type: "TEXT", nullable: false),
                    event_type_code = table.Column<string>(type: "TEXT", nullable: false),
                    user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    username = table.Column<string>(type: "TEXT", nullable: true),
                    details_json = table.Column<string>(type: "TEXT", nullable: true),
                    correlation_id = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_aud_security_event", x => x.event_id);
                    table.CheckConstraint("ck_aud_security_event_details_json", "details_json IS NULL OR json_valid(details_json)");
                    table.CheckConstraint("ck_aud_security_event_event_type_code", "event_type_code IN ('LOGIN_SUCCESS','LOGIN_FAILURE','LOCKOUT','LOGOUT','PASSWORD_CHANGED','ROLE_GRANT_CHANGED','APPROVAL_RULE_CHANGED','PERIOD_CLOSED','PERIOD_REOPENED','BACKUP_CREATED','BACKUP_RESTORED','MIGRATION_APPLIED','CLOCK_ROLLBACK_DETECTED','INTEGRITY_CHECK')");
                });

            migrationBuilder.CreateTable(
                name: "idn_permission",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    permission_code = table.Column<string>(type: "TEXT", nullable: false),
                    module_code = table.Column<string>(type: "TEXT", nullable: false),
                    description = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_idn_permission", x => x.id);
                    table.CheckConstraint("ck_idn_permission_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_idn_permission_module_code", "module_code IN ('ADM','ORG','PER','IDN','INV','TRX','ASG','APR','MNT','REC','AUD','RPT')");
                });

            migrationBuilder.CreateTable(
                name: "idn_role",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    role_code = table.Column<string>(type: "TEXT", nullable: false),
                    name = table.Column<string>(type: "TEXT", nullable: false),
                    description = table.Column<string>(type: "TEXT", nullable: true),
                    is_system = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false),
                    is_active = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_idn_role", x => x.id);
                    table.CheckConstraint("ck_idn_role_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_idn_role_is_active", "is_active IN (0,1)");
                    table.CheckConstraint("ck_idn_role_is_system", "is_system IN (0,1)");
                });

            migrationBuilder.CreateTable(
                name: "inv_item_category",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    parent_category_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    category_code = table.Column<string>(type: "TEXT", nullable: false),
                    name = table.Column<string>(type: "TEXT", nullable: false),
                    name_local = table.Column<string>(type: "TEXT", nullable: true),
                    sort_order = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 0),
                    is_active = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inv_item_category", x => x.id);
                    table.CheckConstraint("ck_inv_item_category_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_inv_item_category_is_active", "is_active IN (0,1)");
                    table.CheckConstraint("ck_inv_item_category_parent_not_self", "parent_category_id IS NULL OR parent_category_id <> id");
                    table.ForeignKey(
                        name: "fk_inv_item_category_parent_category_id",
                        column: x => x.parent_category_id,
                        principalTable: "inv_item_category",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "mnt_inspection_type",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    type_code = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    name = table.Column<string>(type: "TEXT", nullable: false),
                    name_local = table.Column<string>(type: "TEXT", nullable: true),
                    frequency_months = table.Column<int>(type: "INTEGER", nullable: true),
                    is_event_based = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false),
                    is_active = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mnt_inspection_type", x => x.id);
                    table.CheckConstraint("ck_mnt_inspection_type_event_based", "(is_event_based = 1) = (frequency_months IS NULL)");
                    table.CheckConstraint("ck_mnt_inspection_type_frequency_months", "frequency_months IS NULL OR frequency_months > 0");
                    table.CheckConstraint("ck_mnt_inspection_type_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_mnt_inspection_type_is_active", "is_active IN (0,1)");
                    table.CheckConstraint("ck_mnt_inspection_type_is_event_based", "is_event_based IN (0,1)");
                });

            migrationBuilder.CreateTable(
                name: "org_level_type",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    level_code = table.Column<string>(type: "TEXT", nullable: false),
                    name = table.Column<string>(type: "TEXT", nullable: false),
                    name_local = table.Column<string>(type: "TEXT", nullable: true),
                    rank_order = table.Column<int>(type: "INTEGER", nullable: false),
                    is_active = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_org_level_type", x => x.id);
                    table.CheckConstraint("ck_org_level_type_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_org_level_type_is_active", "is_active IN (0,1)");
                    table.CheckConstraint("ck_org_level_type_rank_order", "rank_order > 0");
                });

            migrationBuilder.CreateTable(
                name: "adm_lookup_value",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    lookup_list_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    value_code = table.Column<string>(type: "TEXT", nullable: false),
                    name = table.Column<string>(type: "TEXT", nullable: false),
                    name_local = table.Column<string>(type: "TEXT", nullable: true),
                    sort_order = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 0),
                    is_active = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_adm_lookup_value", x => x.id);
                    table.CheckConstraint("ck_adm_lookup_value_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_adm_lookup_value_is_active", "is_active IN (0,1)");
                    table.ForeignKey(
                        name: "fk_adm_lookup_value_lookup_list_id",
                        column: x => x.lookup_list_id,
                        principalTable: "adm_lookup_list",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "idn_role_permission",
                columns: table => new
                {
                    role_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    permission_id = table.Column<Guid>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_idn_role_permission", x => new { x.role_id, x.permission_id });
                    table.ForeignKey(
                        name: "fk_idn_role_permission_permission_id",
                        column: x => x.permission_id,
                        principalTable: "idn_permission",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_idn_role_permission_role_id",
                        column: x => x.role_id,
                        principalTable: "idn_role",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "mnt_checklist_template",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    template_code = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    version_no = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 1),
                    inspection_type_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    item_category_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    name = table.Column<string>(type: "TEXT", nullable: false),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "DRAFT"),
                    effective_from = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mnt_checklist_template", x => x.id);
                    table.CheckConstraint("ck_mnt_checklist_template_effective_from", "status_code = 'DRAFT' OR effective_from IS NOT NULL");
                    table.CheckConstraint("ck_mnt_checklist_template_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_mnt_checklist_template_status_code", "status_code IN ('DRAFT','ACTIVE','RETIRED')");
                    table.CheckConstraint("ck_mnt_checklist_template_version_no", "version_no > 0");
                    table.ForeignKey(
                        name: "fk_mnt_checklist_template_inspection_type_id",
                        column: x => x.inspection_type_id,
                        principalTable: "mnt_inspection_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mnt_checklist_template_item_category_id",
                        column: x => x.item_category_id,
                        principalTable: "inv_item_category",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "org_level_rule",
                columns: table => new
                {
                    parent_level_type_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    child_level_type_id = table.Column<Guid>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_org_level_rule", x => new { x.parent_level_type_id, x.child_level_type_id });
                    table.CheckConstraint("ck_org_level_rule_parent_child_differ", "parent_level_type_id <> child_level_type_id");
                    table.ForeignKey(
                        name: "fk_org_level_rule_child_level_type_id",
                        column: x => x.child_level_type_id,
                        principalTable: "org_level_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_org_level_rule_parent_level_type_id",
                        column: x => x.parent_level_type_id,
                        principalTable: "org_level_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "org_unit",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    level_type_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    parent_unit_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    unit_code = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    name = table.Column<string>(type: "TEXT", nullable: false),
                    short_name = table.Column<string>(type: "TEXT", nullable: true),
                    name_local = table.Column<string>(type: "TEXT", nullable: true),
                    is_active = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_org_unit", x => x.id);
                    table.CheckConstraint("ck_org_unit_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_org_unit_is_active", "is_active IN (0,1)");
                    table.CheckConstraint("ck_org_unit_parent_not_self", "parent_unit_id IS NULL OR parent_unit_id <> id");
                    table.ForeignKey(
                        name: "fk_org_unit_level_type_id",
                        column: x => x.level_type_id,
                        principalTable: "org_level_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_org_unit_parent_unit_id",
                        column: x => x.parent_unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "inv_item_type",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    category_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    item_code = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    nomenclature = table.Column<string>(type: "TEXT", nullable: false),
                    nomenclature_local = table.Column<string>(type: "TEXT", nullable: true),
                    part_number = table.Column<string>(type: "TEXT", nullable: true),
                    tracking_mode_code = table.Column<string>(type: "TEXT", nullable: false),
                    is_lot_tracked = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false),
                    is_consumable = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false),
                    requires_case_return = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false),
                    unit_of_measure_value_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    is_controlled = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false),
                    is_active = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inv_item_type", x => x.id);
                    table.CheckConstraint("ck_inv_item_type_case_return", "requires_case_return = 0 OR is_consumable = 1");
                    table.CheckConstraint("ck_inv_item_type_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_inv_item_type_is_active", "is_active IN (0,1)");
                    table.CheckConstraint("ck_inv_item_type_is_consumable", "is_consumable IN (0,1)");
                    table.CheckConstraint("ck_inv_item_type_is_controlled", "is_controlled IN (0,1)");
                    table.CheckConstraint("ck_inv_item_type_is_lot_tracked", "is_lot_tracked IN (0,1)");
                    table.CheckConstraint("ck_inv_item_type_requires_case_return", "requires_case_return IN (0,1)");
                    table.CheckConstraint("ck_inv_item_type_serialized_flags", "tracking_mode_code = 'QUANTITY' OR (is_lot_tracked = 0 AND is_consumable = 0)");
                    table.CheckConstraint("ck_inv_item_type_tracking_mode_code", "tracking_mode_code IN ('SERIALIZED','QUANTITY')");
                    table.ForeignKey(
                        name: "fk_inv_item_type_category_id",
                        column: x => x.category_id,
                        principalTable: "inv_item_category",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_inv_item_type_unit_of_measure_value_id",
                        column: x => x.unit_of_measure_value_id,
                        principalTable: "adm_lookup_value",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "per_person",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    personnel_number = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    full_name = table.Column<string>(type: "TEXT", nullable: false),
                    full_name_local = table.Column<string>(type: "TEXT", nullable: true),
                    rank_value_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    category_value_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "ACTIVE"),
                    remarks = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_per_person", x => x.id);
                    table.CheckConstraint("ck_per_person_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_per_person_status_code", "status_code IN ('ACTIVE','INACTIVE')");
                    table.ForeignKey(
                        name: "fk_per_person_category_value_id",
                        column: x => x.category_value_id,
                        principalTable: "adm_lookup_value",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_per_person_rank_value_id",
                        column: x => x.rank_value_id,
                        principalTable: "adm_lookup_value",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "mnt_checklist_item",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    template_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    item_no = table.Column<int>(type: "INTEGER", nullable: false),
                    parameter_text = table.Column<string>(type: "TEXT", nullable: false),
                    parameter_text_local = table.Column<string>(type: "TEXT", nullable: true),
                    response_type_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "PASS_FAIL"),
                    is_mandatory = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mnt_checklist_item", x => x.id);
                    table.CheckConstraint("ck_mnt_checklist_item_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_mnt_checklist_item_is_mandatory", "is_mandatory IN (0,1)");
                    table.CheckConstraint("ck_mnt_checklist_item_item_no", "item_no > 0");
                    table.CheckConstraint("ck_mnt_checklist_item_response_type_code", "response_type_code IN ('PASS_FAIL','PASS_FAIL_NA','TEXT')");
                    table.ForeignKey(
                        name: "fk_mnt_checklist_item_template_id",
                        column: x => x.template_id,
                        principalTable: "mnt_checklist_template",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "apr_rule",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    action_code = table.Column<string>(type: "TEXT", nullable: false),
                    scope_unit_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    include_subunits = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                    requires_approval = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                    effective_from = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    effective_to = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    remarks = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_apr_rule", x => x.id);
                    table.CheckConstraint("ck_apr_rule_action_code", "action_code GLOB '[A-Z][A-Z][A-Z].[A-Z]*'");
                    table.CheckConstraint("ck_apr_rule_effective_to", "effective_to IS NULL OR effective_to >= effective_from");
                    table.CheckConstraint("ck_apr_rule_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_apr_rule_include_subunits", "include_subunits IN (0,1)");
                    table.CheckConstraint("ck_apr_rule_requires_approval", "requires_approval IN (0,1)");
                    table.ForeignKey(
                        name: "fk_apr_rule_scope_unit_id",
                        column: x => x.scope_unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "idn_notification",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    notification_type_code = table.Column<string>(type: "TEXT", nullable: false),
                    severity_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "INFO"),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    title = table.Column<string>(type: "TEXT", nullable: false),
                    message = table.Column<string>(type: "TEXT", nullable: false),
                    subject_type = table.Column<string>(type: "TEXT", nullable: true),
                    subject_id = table.Column<string>(type: "TEXT", nullable: true),
                    dedupe_key = table.Column<string>(type: "TEXT", nullable: true),
                    created_at = table.Column<string>(type: "TEXT", nullable: false),
                    resolved_at = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_idn_notification", x => x.id);
                    table.CheckConstraint("ck_idn_notification_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_idn_notification_notification_type_code", "notification_type_code IN ('APPROVAL_PENDING','ASSIGNMENT_OVERDUE','DISCREPANCY_RAISED','INSPECTION_DUE','LOT_EXPIRY','DUTY_OUTSTANDING','GENERAL')");
                    table.CheckConstraint("ck_idn_notification_severity_code", "severity_code IN ('INFO','WARNING','CRITICAL')");
                    table.CheckConstraint("ck_idn_notification_subject", "(subject_type IS NULL) = (subject_id IS NULL)");
                    table.ForeignKey(
                        name: "fk_idn_notification_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "org_appointment",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    appointment_code = table.Column<string>(type: "TEXT", nullable: false),
                    title = table.Column<string>(type: "TEXT", nullable: false),
                    title_local = table.Column<string>(type: "TEXT", nullable: true),
                    is_active = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_org_appointment", x => x.id);
                    table.CheckConstraint("ck_org_appointment_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_org_appointment_is_active", "is_active IN (0,1)");
                    table.ForeignKey(
                        name: "fk_org_appointment_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "org_location",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    location_code = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    name = table.Column<string>(type: "TEXT", nullable: false),
                    description = table.Column<string>(type: "TEXT", nullable: true),
                    responsible_unit_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    is_active = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_org_location", x => x.id);
                    table.CheckConstraint("ck_org_location_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_org_location_is_active", "is_active IN (0,1)");
                    table.ForeignKey(
                        name: "fk_org_location_responsible_unit_id",
                        column: x => x.responsible_unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "trx_document_series",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    document_kind_code = table.Column<string>(type: "TEXT", nullable: false),
                    calendar_year = table.Column<int>(type: "INTEGER", nullable: false),
                    prefix = table.Column<string>(type: "TEXT", nullable: false),
                    last_number = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 0L),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trx_document_series", x => x.id);
                    table.CheckConstraint("ck_trx_document_series_calendar_year", "calendar_year BETWEEN 2000 AND 2999");
                    table.CheckConstraint("ck_trx_document_series_document_kind_code", "document_kind_code IN ('OPENING_BALANCE','RECEIPT','TRANSFER','OWNERSHIP_TRANSFER','CUSTODY_CHANGE','ISSUE','RETURN','DUTY_OUT','DUTY_IN','MAINTENANCE_OUT','MAINTENANCE_IN','ADJUSTMENT_INCREASE','ADJUSTMENT_DECREASE','WRITE_OFF','REVERSAL','IDENTIFIER_CORRECTION')");
                    table.CheckConstraint("ck_trx_document_series_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_trx_document_series_last_number", "last_number >= 0");
                    table.ForeignKey(
                        name: "fk_trx_document_series_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "inv_authorization",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    item_type_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    authorized_quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    effective_from = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    effective_to = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    authority_reference = table.Column<string>(type: "TEXT", nullable: true),
                    remarks = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inv_authorization", x => x.id);
                    table.CheckConstraint("ck_inv_authorization_authorized_quantity", "authorized_quantity >= 0");
                    table.CheckConstraint("ck_inv_authorization_effective_to", "effective_to IS NULL OR effective_to >= effective_from");
                    table.CheckConstraint("ck_inv_authorization_id_length", "length(id) = 36");
                    table.ForeignKey(
                        name: "fk_inv_authorization_item_type_id",
                        column: x => x.item_type_id,
                        principalTable: "inv_item_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_inv_authorization_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "inv_lot",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    item_type_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    lot_number = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    manufacture_date = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    expiry_date = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    lot_status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "ACTIVE"),
                    remarks = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inv_lot", x => x.id);
                    table.CheckConstraint("ck_inv_lot_expiry_date", "expiry_date IS NULL OR manufacture_date IS NULL OR expiry_date >= manufacture_date");
                    table.CheckConstraint("ck_inv_lot_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_inv_lot_lot_status_code", "lot_status_code IN ('ACTIVE','EXPIRED','BLOCKED')");
                    table.ForeignKey(
                        name: "fk_inv_lot_item_type_id",
                        column: x => x.item_type_id,
                        principalTable: "inv_item_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "inv_serialized_item",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    item_type_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    serial_number = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    charge_status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "PENDING"),
                    serviceability_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "SERVICEABLE"),
                    remarks = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inv_serialized_item", x => x.id);
                    table.CheckConstraint("ck_inv_serialized_item_charge_status_code", "charge_status_code IN ('PENDING','ON_CHARGE','STRUCK_OFF','VOID')");
                    table.CheckConstraint("ck_inv_serialized_item_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_inv_serialized_item_serviceability_code", "serviceability_code IN ('SERVICEABLE','UNSERVICEABLE','UNDER_MAINTENANCE')");
                    table.ForeignKey(
                        name: "fk_inv_serialized_item_item_type_id",
                        column: x => x.item_type_id,
                        principalTable: "inv_item_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "idn_user",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    username = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    display_name = table.Column<string>(type: "TEXT", nullable: false),
                    password_hash = table.Column<string>(type: "TEXT", nullable: true),
                    person_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "ACTIVE"),
                    must_change_password = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                    failed_login_count = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 0),
                    lockout_until_at = table.Column<string>(type: "TEXT", nullable: true),
                    last_login_at = table.Column<string>(type: "TEXT", nullable: true),
                    password_changed_at = table.Column<string>(type: "TEXT", nullable: true),
                    is_system = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false),
                    created_at = table.Column<string>(type: "TEXT", nullable: false),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_idn_user", x => x.id);
                    table.CheckConstraint("ck_idn_user_failed_login_count", "failed_login_count >= 0");
                    table.CheckConstraint("ck_idn_user_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_idn_user_is_system", "is_system IN (0,1)");
                    table.CheckConstraint("ck_idn_user_must_change_password", "must_change_password IN (0,1)");
                    table.CheckConstraint("ck_idn_user_password_hash", "is_system = 1 OR password_hash IS NOT NULL");
                    table.CheckConstraint("ck_idn_user_status_code", "status_code IN ('ACTIVE','DISABLED')");
                    table.ForeignKey(
                        name: "fk_idn_user_person_id",
                        column: x => x.person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "per_flag",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    person_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    flag_type_value_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    reason = table.Column<string>(type: "TEXT", nullable: false),
                    raised_at = table.Column<string>(type: "TEXT", nullable: false),
                    cleared_at = table.Column<string>(type: "TEXT", nullable: true),
                    clearance_remarks = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_per_flag", x => x.id);
                    table.CheckConstraint("ck_per_flag_clearance_remarks", "cleared_at IS NULL OR clearance_remarks IS NOT NULL");
                    table.CheckConstraint("ck_per_flag_cleared_at", "cleared_at IS NULL OR cleared_at >= raised_at");
                    table.CheckConstraint("ck_per_flag_id_length", "length(id) = 36");
                    table.ForeignKey(
                        name: "fk_per_flag_flag_type_value_id",
                        column: x => x.flag_type_value_id,
                        principalTable: "adm_lookup_value",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_per_flag_person_id",
                        column: x => x.person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "per_posting",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    person_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    posting_type_code = table.Column<string>(type: "TEXT", nullable: false),
                    from_date = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    to_date = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    remarks = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_per_posting", x => x.id);
                    table.CheckConstraint("ck_per_posting_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_per_posting_posting_type_code", "posting_type_code IN ('POSTED','ATTACHED')");
                    table.CheckConstraint("ck_per_posting_to_date", "to_date IS NULL OR to_date >= from_date");
                    table.ForeignKey(
                        name: "fk_per_posting_person_id",
                        column: x => x.person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_per_posting_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "per_team",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    team_code = table.Column<string>(type: "TEXT", nullable: false),
                    name = table.Column<string>(type: "TEXT", nullable: false),
                    leader_person_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    is_active = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_per_team", x => x.id);
                    table.CheckConstraint("ck_per_team_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_per_team_is_active", "is_active IN (0,1)");
                    table.ForeignKey(
                        name: "fk_per_team_leader_person_id",
                        column: x => x.leader_person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_per_team_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "apr_rule_step",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    rule_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    step_no = table.Column<int>(type: "INTEGER", nullable: false),
                    required_role_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    required_appointment_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    allow_prior_step_approver = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_apr_rule_step", x => x.id);
                    table.CheckConstraint("ck_apr_rule_step_allow_prior_step_approver", "allow_prior_step_approver IN (0,1)");
                    table.CheckConstraint("ck_apr_rule_step_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_apr_rule_step_requirement", "(required_role_id IS NULL) <> (required_appointment_id IS NULL)");
                    table.CheckConstraint("ck_apr_rule_step_step_no", "step_no > 0");
                    table.ForeignKey(
                        name: "fk_apr_rule_step_required_appointment_id",
                        column: x => x.required_appointment_id,
                        principalTable: "org_appointment",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_apr_rule_step_required_role_id",
                        column: x => x.required_role_id,
                        principalTable: "idn_role",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_apr_rule_step_rule_id",
                        column: x => x.rule_id,
                        principalTable: "apr_rule",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "per_appointment_holding",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    appointment_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    person_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    from_date = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    to_date = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    is_acting = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_per_appointment_holding", x => x.id);
                    table.CheckConstraint("ck_per_appointment_holding_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_per_appointment_holding_is_acting", "is_acting IN (0,1)");
                    table.CheckConstraint("ck_per_appointment_holding_to_date", "to_date IS NULL OR to_date >= from_date");
                    table.ForeignKey(
                        name: "fk_per_appointment_holding_appointment_id",
                        column: x => x.appointment_id,
                        principalTable: "org_appointment",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_per_appointment_holding_person_id",
                        column: x => x.person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "org_store",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    store_code = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    name = table.Column<string>(type: "TEXT", nullable: false),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    location_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    store_type_value_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    custodian_appointment_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    is_active = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_org_store", x => x.id);
                    table.CheckConstraint("ck_org_store_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_org_store_is_active", "is_active IN (0,1)");
                    table.ForeignKey(
                        name: "fk_org_store_custodian_appointment_id",
                        column: x => x.custodian_appointment_id,
                        principalTable: "org_appointment",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_org_store_location_id",
                        column: x => x.location_id,
                        principalTable: "org_location",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_org_store_store_type_value_id",
                        column: x => x.store_type_value_id,
                        principalTable: "adm_lookup_value",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_org_store_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "inv_item_identifier",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    serialized_item_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    identifier_type_value_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    identifier_value = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inv_item_identifier", x => x.id);
                    table.CheckConstraint("ck_inv_item_identifier_id_length", "length(id) = 36");
                    table.ForeignKey(
                        name: "fk_inv_item_identifier_identifier_type_value_id",
                        column: x => x.identifier_type_value_id,
                        principalTable: "adm_lookup_value",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_inv_item_identifier_serialized_item_id",
                        column: x => x.serialized_item_id,
                        principalTable: "inv_serialized_item",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "apr_request",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    action_code = table.Column<string>(type: "TEXT", nullable: false),
                    subject_type = table.Column<string>(type: "TEXT", nullable: false),
                    subject_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    subject_reference = table.Column<string>(type: "TEXT", nullable: false),
                    scope_unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    rule_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    maker_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "PENDING"),
                    submitted_at = table.Column<string>(type: "TEXT", nullable: false),
                    completed_at = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_apr_request", x => x.id);
                    table.CheckConstraint("ck_apr_request_completed_at", "status_code = 'PENDING' OR completed_at IS NOT NULL");
                    table.CheckConstraint("ck_apr_request_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_apr_request_status_code", "status_code IN ('PENDING','APPROVED','REJECTED','WITHDRAWN')");
                    table.ForeignKey(
                        name: "fk_apr_request_maker_user_id",
                        column: x => x.maker_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_apr_request_rule_id",
                        column: x => x.rule_id,
                        principalTable: "apr_rule",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_apr_request_scope_unit_id",
                        column: x => x.scope_unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "idn_notification_recipient",
                columns: table => new
                {
                    notification_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    read_at = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_idn_notification_recipient", x => new { x.notification_id, x.user_id });
                    table.ForeignKey(
                        name: "fk_idn_notification_recipient_notification_id",
                        column: x => x.notification_id,
                        principalTable: "idn_notification",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_idn_notification_recipient_user_id",
                        column: x => x.user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "idn_user_role",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    role_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    scope_unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    include_subunits = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                    valid_from = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    valid_to = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_idn_user_role", x => x.id);
                    table.CheckConstraint("ck_idn_user_role_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_idn_user_role_include_subunits", "include_subunits IN (0,1)");
                    table.CheckConstraint("ck_idn_user_role_valid_to", "valid_to IS NULL OR valid_to >= valid_from");
                    table.ForeignKey(
                        name: "fk_idn_user_role_role_id",
                        column: x => x.role_id,
                        principalTable: "idn_role",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_idn_user_role_scope_unit_id",
                        column: x => x.scope_unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_idn_user_role_user_id",
                        column: x => x.user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "trx_accounting_period",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    start_date = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    end_date = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "OPEN"),
                    closed_at = table.Column<string>(type: "TEXT", nullable: true),
                    closed_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trx_accounting_period", x => x.id);
                    table.CheckConstraint("ck_trx_accounting_period_closed", "status_code = 'OPEN' OR (closed_at IS NOT NULL AND closed_by_user_id IS NOT NULL)");
                    table.CheckConstraint("ck_trx_accounting_period_end_date", "end_date >= start_date");
                    table.CheckConstraint("ck_trx_accounting_period_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_trx_accounting_period_status_code", "status_code IN ('OPEN','CLOSED')");
                    table.ForeignKey(
                        name: "fk_trx_accounting_period_closed_by_user_id",
                        column: x => x.closed_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_accounting_period_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "per_team_member",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    team_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    person_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    from_date = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    to_date = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_per_team_member", x => x.id);
                    table.CheckConstraint("ck_per_team_member_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_per_team_member_to_date", "to_date IS NULL OR to_date >= from_date");
                    table.ForeignKey(
                        name: "fk_per_team_member_person_id",
                        column: x => x.person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_per_team_member_team_id",
                        column: x => x.team_id,
                        principalTable: "per_team",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "inv_holding",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    item_type_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    serialized_item_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    lot_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    owner_unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    store_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    presence_code = table.Column<string>(type: "TEXT", nullable: false),
                    custodian_appointment_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    custodian_person_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    assigned_person_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    assigned_team_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    last_entry_seq = table.Column<long>(type: "INTEGER", nullable: false),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inv_holding", x => x.id);
                    table.CheckConstraint("ck_inv_holding_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_inv_holding_presence_code", "presence_code IN ('IN_STORE','OUT_ON_DUTY','AWAY_FOR_MAINTENANCE')");
                    table.CheckConstraint("ck_inv_holding_quantity", "quantity > 0");
                    table.CheckConstraint("ck_inv_holding_serialized_unit", "serialized_item_id IS NULL OR (quantity = 1 AND lot_id IS NULL)");
                    table.CheckConstraint("ck_inv_holding_single_assignee", "assigned_person_id IS NULL OR assigned_team_id IS NULL");
                    table.CheckConstraint("ck_inv_holding_single_custodian", "(custodian_appointment_id IS NULL) <> (custodian_person_id IS NULL)");
                    table.ForeignKey(
                        name: "fk_inv_holding_assigned_person_id",
                        column: x => x.assigned_person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_inv_holding_assigned_team_id",
                        column: x => x.assigned_team_id,
                        principalTable: "per_team",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_inv_holding_custodian_appointment_id",
                        column: x => x.custodian_appointment_id,
                        principalTable: "org_appointment",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_inv_holding_custodian_person_id",
                        column: x => x.custodian_person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_inv_holding_item_type_id",
                        column: x => x.item_type_id,
                        principalTable: "inv_item_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_inv_holding_lot_id",
                        column: x => x.lot_id,
                        principalTable: "inv_lot",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_inv_holding_owner_unit_id",
                        column: x => x.owner_unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_inv_holding_serialized_item_id",
                        column: x => x.serialized_item_id,
                        principalTable: "inv_serialized_item",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_inv_holding_store_id",
                        column: x => x.store_id,
                        principalTable: "org_store",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "mnt_schedule",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    inspection_type_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    store_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    item_category_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    next_due_date = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    is_active = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mnt_schedule", x => x.id);
                    table.CheckConstraint("ck_mnt_schedule_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_mnt_schedule_is_active", "is_active IN (0,1)");
                    table.ForeignKey(
                        name: "fk_mnt_schedule_inspection_type_id",
                        column: x => x.inspection_type_id,
                        principalTable: "mnt_inspection_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mnt_schedule_item_category_id",
                        column: x => x.item_category_id,
                        principalTable: "inv_item_category",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mnt_schedule_store_id",
                        column: x => x.store_id,
                        principalTable: "org_store",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mnt_schedule_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rec_verification",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    verification_number = table.Column<string>(type: "TEXT", nullable: false),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    store_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    verification_type_value_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    started_at = table.Column<string>(type: "TEXT", nullable: false),
                    completed_at = table.Column<string>(type: "TEXT", nullable: true),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "OPEN"),
                    recorded_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    source_reference = table.Column<string>(type: "TEXT", nullable: true),
                    remarks = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rec_verification", x => x.id);
                    table.CheckConstraint("ck_rec_verification_completed", "status_code <> 'COMPLETED' OR completed_at IS NOT NULL");
                    table.CheckConstraint("ck_rec_verification_completed_at", "completed_at IS NULL OR completed_at >= started_at");
                    table.CheckConstraint("ck_rec_verification_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_rec_verification_status_code", "status_code IN ('OPEN','COMPLETED','CANCELLED')");
                    table.ForeignKey(
                        name: "fk_rec_verification_recorded_by_user_id",
                        column: x => x.recorded_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_verification_store_id",
                        column: x => x.store_id,
                        principalTable: "org_store",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_verification_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_verification_verification_type_value_id",
                        column: x => x.verification_type_value_id,
                        principalTable: "adm_lookup_value",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "apr_request_step",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    request_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    step_no = table.Column<int>(type: "INTEGER", nullable: false),
                    required_role_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    required_appointment_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    allow_prior_step_approver = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false),
                    decision_code = table.Column<string>(type: "TEXT", nullable: true),
                    decided_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    acting_appointment_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    decided_at = table.Column<string>(type: "TEXT", nullable: true),
                    remarks = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_apr_request_step", x => x.id);
                    table.CheckConstraint("ck_apr_request_step_allow_prior_step_approver", "allow_prior_step_approver IN (0,1)");
                    table.CheckConstraint("ck_apr_request_step_decision", "(decision_code IS NULL) = (decided_by_user_id IS NULL) AND (decision_code IS NULL) = (decided_at IS NULL)");
                    table.CheckConstraint("ck_apr_request_step_decision_code", "decision_code IS NULL OR decision_code IN ('APPROVED','REJECTED')");
                    table.CheckConstraint("ck_apr_request_step_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_apr_request_step_rejection_reason", "decision_code IS NOT 'REJECTED' OR remarks IS NOT NULL");
                    table.CheckConstraint("ck_apr_request_step_requirement", "(required_role_id IS NULL) <> (required_appointment_id IS NULL)");
                    table.CheckConstraint("ck_apr_request_step_step_no", "step_no > 0");
                    table.ForeignKey(
                        name: "fk_apr_request_step_acting_appointment_id",
                        column: x => x.acting_appointment_id,
                        principalTable: "org_appointment",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_apr_request_step_decided_by_user_id",
                        column: x => x.decided_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_apr_request_step_request_id",
                        column: x => x.request_id,
                        principalTable: "apr_request",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_apr_request_step_required_appointment_id",
                        column: x => x.required_appointment_id,
                        principalTable: "org_appointment",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_apr_request_step_required_role_id",
                        column: x => x.required_role_id,
                        principalTable: "idn_role",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "mnt_case",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    case_number = table.Column<string>(type: "TEXT", nullable: false),
                    serialized_item_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    opened_at = table.Column<string>(type: "TEXT", nullable: false),
                    opened_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "OPEN"),
                    return_to_service_request_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    outcome_remarks = table.Column<string>(type: "TEXT", nullable: true),
                    closed_at = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mnt_case", x => x.id);
                    table.CheckConstraint("ck_mnt_case_closed_at", "status_code NOT LIKE 'CLOSED%' OR closed_at IS NOT NULL");
                    table.CheckConstraint("ck_mnt_case_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_mnt_case_status_code", "status_code IN ('OPEN','IN_PROGRESS','AWAITING_APPROVAL','CLOSED_SERVICEABLE','CLOSED_NOT_RECTIFIABLE','CANCELLED')");
                    table.ForeignKey(
                        name: "fk_mnt_case_opened_by_user_id",
                        column: x => x.opened_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mnt_case_return_to_service_request_id",
                        column: x => x.return_to_service_request_id,
                        principalTable: "apr_request",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mnt_case_serialized_item_id",
                        column: x => x.serialized_item_id,
                        principalTable: "inv_serialized_item",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rpt_generated_report",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    report_code = table.Column<string>(type: "TEXT", nullable: false),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    accounting_period_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    as_of_at = table.Column<string>(type: "TEXT", nullable: false),
                    parameters_json = table.Column<string>(type: "TEXT", nullable: true),
                    output_format_code = table.Column<string>(type: "TEXT", nullable: false),
                    generated_at = table.Column<string>(type: "TEXT", nullable: false),
                    generated_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ledger_watermark = table.Column<long>(type: "INTEGER", nullable: false),
                    audit_watermark = table.Column<long>(type: "INTEGER", nullable: false),
                    audit_digest = table.Column<string>(type: "TEXT", nullable: true),
                    supersedes_report_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    file_name = table.Column<string>(type: "TEXT", nullable: false),
                    content_sha256 = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rpt_generated_report", x => x.id);
                    table.CheckConstraint("ck_rpt_generated_report_content_sha256", "length(content_sha256) = 64");
                    table.CheckConstraint("ck_rpt_generated_report_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_rpt_generated_report_output_format_code", "output_format_code IN ('PDF','XLSX')");
                    table.CheckConstraint("ck_rpt_generated_report_parameters_json", "parameters_json IS NULL OR json_valid(parameters_json)");
                    table.ForeignKey(
                        name: "fk_rpt_generated_report_accounting_period_id",
                        column: x => x.accounting_period_id,
                        principalTable: "trx_accounting_period",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rpt_generated_report_generated_by_user_id",
                        column: x => x.generated_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rpt_generated_report_supersedes_report_id",
                        column: x => x.supersedes_report_id,
                        principalTable: "rpt_generated_report",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rpt_generated_report_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "trx_document",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    document_kind_code = table.Column<string>(type: "TEXT", nullable: false),
                    document_number = table.Column<string>(type: "TEXT", nullable: false),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "DRAFT"),
                    effective_at = table.Column<string>(type: "TEXT", nullable: false),
                    created_at = table.Column<string>(type: "TEXT", nullable: false),
                    maker_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    submitted_at = table.Column<string>(type: "TEXT", nullable: true),
                    approval_request_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    posted_at = table.Column<string>(type: "TEXT", nullable: true),
                    posted_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    accounting_period_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    from_store_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    to_store_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    owner_unit_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    presence_code = table.Column<string>(type: "TEXT", nullable: true),
                    to_custodian_appointment_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    to_custodian_person_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    reverses_document_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    corrects_document_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    source_reference = table.Column<string>(type: "TEXT", nullable: true),
                    responsible_person_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    authority_reference = table.Column<string>(type: "TEXT", nullable: true),
                    remarks = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trx_document", x => x.id);
                    table.CheckConstraint("ck_trx_document_correction", "corrects_document_id IS NULL OR document_kind_code NOT IN ('REVERSAL','IDENTIFIER_CORRECTION')");
                    table.CheckConstraint("ck_trx_document_document_kind_code", "document_kind_code IN ('OPENING_BALANCE','RECEIPT','TRANSFER','OWNERSHIP_TRANSFER','CUSTODY_CHANGE','ISSUE','RETURN','DUTY_OUT','DUTY_IN','MAINTENANCE_OUT','MAINTENANCE_IN','ADJUSTMENT_INCREASE','ADJUSTMENT_DECREASE','WRITE_OFF','REVERSAL','IDENTIFIER_CORRECTION')");
                    table.CheckConstraint("ck_trx_document_effective_at", "effective_at <= created_at");
                    table.CheckConstraint("ck_trx_document_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_trx_document_posted", "status_code <> 'POSTED' OR (posted_at IS NOT NULL AND posted_by_user_id IS NOT NULL AND accounting_period_id IS NOT NULL)");
                    table.CheckConstraint("ck_trx_document_presence_code", "presence_code IS NULL OR presence_code IN ('IN_STORE','OUT_ON_DUTY','AWAY_FOR_MAINTENANCE')");
                    table.CheckConstraint("ck_trx_document_reversal", "(document_kind_code = 'REVERSAL') = (reverses_document_id IS NOT NULL)");
                    table.CheckConstraint("ck_trx_document_status_code", "status_code IN ('DRAFT','SUBMITTED','APPROVED','REJECTED','POSTED','CANCELLED')");
                    table.CheckConstraint("ck_trx_document_submitted", "status_code NOT IN ('SUBMITTED','APPROVED','REJECTED','POSTED') OR submitted_at IS NOT NULL");
                    table.CheckConstraint("ck_trx_document_to_custodian", "to_custodian_appointment_id IS NULL OR to_custodian_person_id IS NULL");
                    table.CheckConstraint("ck_trx_document_to_store_id", "from_store_id IS NULL OR to_store_id IS NULL OR from_store_id <> to_store_id");
                    table.ForeignKey(
                        name: "fk_trx_document_accounting_period_id",
                        column: x => x.accounting_period_id,
                        principalTable: "trx_accounting_period",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_document_approval_request_id",
                        column: x => x.approval_request_id,
                        principalTable: "apr_request",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_document_corrects_document_id",
                        column: x => x.corrects_document_id,
                        principalTable: "trx_document",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_document_from_store_id",
                        column: x => x.from_store_id,
                        principalTable: "org_store",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_document_maker_user_id",
                        column: x => x.maker_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_document_owner_unit_id",
                        column: x => x.owner_unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_document_posted_by_user_id",
                        column: x => x.posted_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_document_responsible_person_id",
                        column: x => x.responsible_person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_document_reverses_document_id",
                        column: x => x.reverses_document_id,
                        principalTable: "trx_document",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_document_to_custodian_appointment_id",
                        column: x => x.to_custodian_appointment_id,
                        principalTable: "org_appointment",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_document_to_custodian_person_id",
                        column: x => x.to_custodian_person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_document_to_store_id",
                        column: x => x.to_store_id,
                        principalTable: "org_store",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_document_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "mnt_inspection",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    inspection_number = table.Column<string>(type: "TEXT", nullable: false),
                    inspection_type_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    template_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    schedule_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    store_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    inspected_at = table.Column<string>(type: "TEXT", nullable: false),
                    created_at = table.Column<string>(type: "TEXT", nullable: false),
                    inspector_person_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    supervisor_person_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "DRAFT"),
                    approval_request_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    recorded_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    source_reference = table.Column<string>(type: "TEXT", nullable: true),
                    remarks = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mnt_inspection", x => x.id);
                    table.CheckConstraint("ck_mnt_inspection_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_mnt_inspection_inspected_at", "inspected_at <= created_at");
                    table.CheckConstraint("ck_mnt_inspection_status_code", "status_code IN ('DRAFT','SUBMITTED','APPROVED','REJECTED','CANCELLED')");
                    table.ForeignKey(
                        name: "fk_mnt_inspection_approval_request_id",
                        column: x => x.approval_request_id,
                        principalTable: "apr_request",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mnt_inspection_inspection_type_id",
                        column: x => x.inspection_type_id,
                        principalTable: "mnt_inspection_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mnt_inspection_inspector_person_id",
                        column: x => x.inspector_person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mnt_inspection_recorded_by_user_id",
                        column: x => x.recorded_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mnt_inspection_schedule_id",
                        column: x => x.schedule_id,
                        principalTable: "mnt_schedule",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mnt_inspection_store_id",
                        column: x => x.store_id,
                        principalTable: "org_store",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mnt_inspection_supervisor_person_id",
                        column: x => x.supervisor_person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mnt_inspection_template_id",
                        column: x => x.template_id,
                        principalTable: "mnt_checklist_template",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mnt_inspection_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rec_count_line",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    verification_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    item_type_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    serialized_item_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    lot_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    book_quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    book_entry_seq = table.Column<long>(type: "INTEGER", nullable: false),
                    counted_quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    remarks = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rec_count_line", x => x.id);
                    table.CheckConstraint("ck_rec_count_line_book_quantity", "book_quantity >= 0");
                    table.CheckConstraint("ck_rec_count_line_counted_quantity", "counted_quantity >= 0");
                    table.CheckConstraint("ck_rec_count_line_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_rec_count_line_serialized_unit", "serialized_item_id IS NULL OR (book_quantity IN (0,1) AND counted_quantity IN (0,1) AND lot_id IS NULL)");
                    table.ForeignKey(
                        name: "fk_rec_count_line_item_type_id",
                        column: x => x.item_type_id,
                        principalTable: "inv_item_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_count_line_lot_id",
                        column: x => x.lot_id,
                        principalTable: "inv_lot",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_count_line_serialized_item_id",
                        column: x => x.serialized_item_id,
                        principalTable: "inv_serialized_item",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_count_line_verification_id",
                        column: x => x.verification_id,
                        principalTable: "rec_verification",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rec_verification_member",
                columns: table => new
                {
                    verification_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    person_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    member_role = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rec_verification_member", x => new { x.verification_id, x.person_id });
                    table.ForeignKey(
                        name: "fk_rec_verification_member_person_id",
                        column: x => x.person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_verification_member_verification_id",
                        column: x => x.verification_id,
                        principalTable: "rec_verification",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "mnt_case_entry",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    case_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    entry_at = table.Column<string>(type: "TEXT", nullable: false),
                    person_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    entry_text = table.Column<string>(type: "TEXT", nullable: false),
                    recorded_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    created_at = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mnt_case_entry", x => x.id);
                    table.CheckConstraint("ck_mnt_case_entry_id_length", "length(id) = 36");
                    table.ForeignKey(
                        name: "fk_mnt_case_entry_case_id",
                        column: x => x.case_id,
                        principalTable: "mnt_case",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mnt_case_entry_person_id",
                        column: x => x.person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mnt_case_entry_recorded_by_user_id",
                        column: x => x.recorded_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rpt_generated_report_content",
                columns: table => new
                {
                    report_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    content = table.Column<byte[]>(type: "BLOB", nullable: false),
                    byte_length = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rpt_generated_report_content", x => x.report_id);
                    table.CheckConstraint("ck_rpt_generated_report_content_byte_length", "byte_length = length(content)");
                    table.ForeignKey(
                        name: "fk_rpt_generated_report_content_report_id",
                        column: x => x.report_id,
                        principalTable: "rpt_generated_report",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "asg_assignment",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    assignment_number = table.Column<string>(type: "TEXT", nullable: false),
                    assignment_type_code = table.Column<string>(type: "TEXT", nullable: false),
                    person_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    team_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    responsible_person_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    issue_document_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    start_date = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    expected_end_date = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "PENDING"),
                    closed_at = table.Column<string>(type: "TEXT", nullable: true),
                    authorization_reference = table.Column<string>(type: "TEXT", nullable: true),
                    remarks = table.Column<string>(type: "TEXT", nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_asg_assignment", x => x.id);
                    table.CheckConstraint("ck_asg_assignment_assignee", "(assignment_type_code = 'INDIVIDUAL' AND person_id IS NOT NULL AND team_id IS NULL) OR (assignment_type_code = 'TEAM' AND team_id IS NOT NULL AND person_id IS NULL AND responsible_person_id IS NOT NULL)");
                    table.CheckConstraint("ck_asg_assignment_assignment_type_code", "assignment_type_code IN ('INDIVIDUAL','TEAM')");
                    table.CheckConstraint("ck_asg_assignment_closed_at", "status_code <> 'CLOSED' OR closed_at IS NOT NULL");
                    table.CheckConstraint("ck_asg_assignment_expected_end_date", "expected_end_date IS NULL OR expected_end_date >= start_date");
                    table.CheckConstraint("ck_asg_assignment_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_asg_assignment_status_code", "status_code IN ('PENDING','ACTIVE','CLOSED','CANCELLED')");
                    table.ForeignKey(
                        name: "fk_asg_assignment_created_by_user_id",
                        column: x => x.created_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_asg_assignment_issue_document_id",
                        column: x => x.issue_document_id,
                        principalTable: "trx_document",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_asg_assignment_person_id",
                        column: x => x.person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_asg_assignment_responsible_person_id",
                        column: x => x.responsible_person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_asg_assignment_team_id",
                        column: x => x.team_id,
                        principalTable: "per_team",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_asg_assignment_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "trx_document_line",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    document_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    line_no = table.Column<int>(type: "INTEGER", nullable: false),
                    item_type_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    serialized_item_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    lot_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    person_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    team_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    related_line_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    quantity_returned = table.Column<int>(type: "INTEGER", nullable: true),
                    quantity_expended = table.Column<int>(type: "INTEGER", nullable: true),
                    cases_deposited = table.Column<int>(type: "INTEGER", nullable: true),
                    return_condition_value_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    line_remarks = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trx_document_line", x => x.id);
                    table.CheckConstraint("ck_trx_document_line_cases_deposited", "cases_deposited IS NULL OR cases_deposited >= 0");
                    table.CheckConstraint("ck_trx_document_line_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_trx_document_line_line_no", "line_no > 0");
                    table.CheckConstraint("ck_trx_document_line_quantity", "quantity > 0");
                    table.CheckConstraint("ck_trx_document_line_quantity_expended", "quantity_expended IS NULL OR quantity_expended >= 0");
                    table.CheckConstraint("ck_trx_document_line_quantity_returned", "quantity_returned IS NULL OR quantity_returned >= 0");
                    table.CheckConstraint("ck_trx_document_line_returned_total", "quantity_returned IS NULL OR quantity_returned + ifnull(quantity_expended,0) = quantity");
                    table.CheckConstraint("ck_trx_document_line_serialized_unit", "serialized_item_id IS NULL OR (quantity = 1 AND lot_id IS NULL)");
                    table.CheckConstraint("ck_trx_document_line_team_id", "person_id IS NULL OR team_id IS NULL");
                    table.ForeignKey(
                        name: "fk_trx_document_line_document_id",
                        column: x => x.document_id,
                        principalTable: "trx_document",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_document_line_item_type_id",
                        column: x => x.item_type_id,
                        principalTable: "inv_item_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_document_line_lot_id",
                        column: x => x.lot_id,
                        principalTable: "inv_lot",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_document_line_person_id",
                        column: x => x.person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_document_line_related_line_id",
                        column: x => x.related_line_id,
                        principalTable: "trx_document_line",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_document_line_return_condition_value_id",
                        column: x => x.return_condition_value_id,
                        principalTable: "adm_lookup_value",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_document_line_serialized_item_id",
                        column: x => x.serialized_item_id,
                        principalTable: "inv_serialized_item",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_document_line_team_id",
                        column: x => x.team_id,
                        principalTable: "per_team",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "trx_identifier_correction",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    document_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    serialized_item_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    identifier_type_value_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    old_value = table.Column<string>(type: "TEXT", nullable: false),
                    new_value = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trx_identifier_correction", x => x.id);
                    table.CheckConstraint("ck_trx_identifier_correction_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_trx_identifier_correction_new_value", "old_value <> new_value");
                    table.ForeignKey(
                        name: "fk_trx_identifier_correction_document_id",
                        column: x => x.document_id,
                        principalTable: "trx_document",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_identifier_correction_identifier_type_value_id",
                        column: x => x.identifier_type_value_id,
                        principalTable: "adm_lookup_value",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_identifier_correction_serialized_item_id",
                        column: x => x.serialized_item_id,
                        principalTable: "inv_serialized_item",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "mnt_inspection_item",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    inspection_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    serialized_item_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    lot_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    result_code = table.Column<string>(type: "TEXT", nullable: false),
                    remarks = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mnt_inspection_item", x => x.id);
                    table.CheckConstraint("ck_mnt_inspection_item_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_mnt_inspection_item_result_code", "result_code IN ('SATISFACTORY','DEFECTIVE','NOT_INSPECTED')");
                    table.CheckConstraint("ck_mnt_inspection_item_subject", "(serialized_item_id IS NULL) <> (lot_id IS NULL)");
                    table.ForeignKey(
                        name: "fk_mnt_inspection_item_inspection_id",
                        column: x => x.inspection_id,
                        principalTable: "mnt_inspection",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mnt_inspection_item_lot_id",
                        column: x => x.lot_id,
                        principalTable: "inv_lot",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mnt_inspection_item_serialized_item_id",
                        column: x => x.serialized_item_id,
                        principalTable: "inv_serialized_item",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rec_discrepancy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    discrepancy_number = table.Column<string>(type: "TEXT", nullable: false),
                    discrepancy_type_code = table.Column<string>(type: "TEXT", nullable: false),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    store_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    item_type_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    serialized_item_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    lot_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    quantity_difference = table.Column<int>(type: "INTEGER", nullable: false),
                    source_code = table.Column<string>(type: "TEXT", nullable: false),
                    source_count_line_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    source_document_line_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    responsible_person_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    personnel_flag_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    detected_at = table.Column<string>(type: "TEXT", nullable: false),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "OPEN"),
                    resolution_code = table.Column<string>(type: "TEXT", nullable: true),
                    resolution_remarks = table.Column<string>(type: "TEXT", nullable: true),
                    resolution_document_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    approval_request_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    resolved_at = table.Column<string>(type: "TEXT", nullable: true),
                    recorded_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rec_discrepancy", x => x.id);
                    table.CheckConstraint("ck_rec_discrepancy_discrepancy_type_code", "discrepancy_type_code IN ('MISSING_ITEM','QUANTITY_SHORT','QUANTITY_EXCESS','CASES_SHORT','IDENTIFIER_MISMATCH','OTHER')");
                    table.CheckConstraint("ck_rec_discrepancy_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_rec_discrepancy_quantity_difference", "quantity_difference <> 0 OR discrepancy_type_code IN ('IDENTIFIER_MISMATCH','OTHER')");
                    table.CheckConstraint("ck_rec_discrepancy_resolution_code", "resolution_code IS NULL OR resolution_code IN ('RECOVERED','ADJUSTED','WRITTEN_OFF','EXPLAINED')");
                    table.CheckConstraint("ck_rec_discrepancy_resolution_document_id", "resolution_code NOT IN ('ADJUSTED','WRITTEN_OFF') OR resolution_document_id IS NOT NULL");
                    table.CheckConstraint("ck_rec_discrepancy_resolved", "status_code <> 'RESOLVED' OR (resolution_code IS NOT NULL AND resolution_remarks IS NOT NULL AND resolved_at IS NOT NULL)");
                    table.CheckConstraint("ck_rec_discrepancy_source_code", "source_code IN ('VERIFICATION','DUTY_RETURN','OTHER')");
                    table.CheckConstraint("ck_rec_discrepancy_source_count_line_id", "(source_code = 'VERIFICATION') = (source_count_line_id IS NOT NULL)");
                    table.CheckConstraint("ck_rec_discrepancy_source_document_line_id", "(source_code = 'DUTY_RETURN') = (source_document_line_id IS NOT NULL)");
                    table.CheckConstraint("ck_rec_discrepancy_status_code", "status_code IN ('OPEN','UNDER_INVESTIGATION','PENDING_APPROVAL','RESOLVED','CANCELLED')");
                    table.ForeignKey(
                        name: "fk_rec_discrepancy_approval_request_id",
                        column: x => x.approval_request_id,
                        principalTable: "apr_request",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_discrepancy_item_type_id",
                        column: x => x.item_type_id,
                        principalTable: "inv_item_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_discrepancy_lot_id",
                        column: x => x.lot_id,
                        principalTable: "inv_lot",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_discrepancy_personnel_flag_id",
                        column: x => x.personnel_flag_id,
                        principalTable: "per_flag",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_discrepancy_recorded_by_user_id",
                        column: x => x.recorded_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_discrepancy_resolution_document_id",
                        column: x => x.resolution_document_id,
                        principalTable: "trx_document",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_discrepancy_responsible_person_id",
                        column: x => x.responsible_person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_discrepancy_serialized_item_id",
                        column: x => x.serialized_item_id,
                        principalTable: "inv_serialized_item",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_discrepancy_source_count_line_id",
                        column: x => x.source_count_line_id,
                        principalTable: "rec_count_line",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_discrepancy_source_document_line_id",
                        column: x => x.source_document_line_id,
                        principalTable: "trx_document_line",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_discrepancy_store_id",
                        column: x => x.store_id,
                        principalTable: "org_store",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_discrepancy_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "trx_ledger_entry",
                columns: table => new
                {
                    entry_seq = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    document_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    document_line_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    item_type_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    serialized_item_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    lot_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    owner_unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    store_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    presence_code = table.Column<string>(type: "TEXT", nullable: false),
                    custodian_appointment_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    custodian_person_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    assigned_person_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    assigned_team_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    quantity_delta = table.Column<int>(type: "INTEGER", nullable: false),
                    effective_at = table.Column<string>(type: "TEXT", nullable: false),
                    posted_at = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trx_ledger_entry", x => x.entry_seq);
                    table.CheckConstraint("ck_trx_ledger_entry_presence_code", "presence_code IN ('IN_STORE','OUT_ON_DUTY','AWAY_FOR_MAINTENANCE')");
                    table.CheckConstraint("ck_trx_ledger_entry_quantity_delta", "quantity_delta <> 0");
                    table.CheckConstraint("ck_trx_ledger_entry_serialized_unit", "serialized_item_id IS NULL OR (abs(quantity_delta) = 1 AND lot_id IS NULL)");
                    table.CheckConstraint("ck_trx_ledger_entry_single_assignee", "assigned_person_id IS NULL OR assigned_team_id IS NULL");
                    table.CheckConstraint("ck_trx_ledger_entry_single_custodian", "(custodian_appointment_id IS NULL) <> (custodian_person_id IS NULL)");
                    table.ForeignKey(
                        name: "fk_trx_ledger_entry_assigned_person_id",
                        column: x => x.assigned_person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_ledger_entry_assigned_team_id",
                        column: x => x.assigned_team_id,
                        principalTable: "per_team",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_ledger_entry_custodian_appointment_id",
                        column: x => x.custodian_appointment_id,
                        principalTable: "org_appointment",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_ledger_entry_custodian_person_id",
                        column: x => x.custodian_person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_ledger_entry_document_id",
                        column: x => x.document_id,
                        principalTable: "trx_document",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_ledger_entry_document_line_id",
                        column: x => x.document_line_id,
                        principalTable: "trx_document_line",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_ledger_entry_item_type_id",
                        column: x => x.item_type_id,
                        principalTable: "inv_item_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_ledger_entry_lot_id",
                        column: x => x.lot_id,
                        principalTable: "inv_lot",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_ledger_entry_owner_unit_id",
                        column: x => x.owner_unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_ledger_entry_serialized_item_id",
                        column: x => x.serialized_item_id,
                        principalTable: "inv_serialized_item",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_ledger_entry_store_id",
                        column: x => x.store_id,
                        principalTable: "org_store",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "mnt_defect",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    defect_number = table.Column<string>(type: "TEXT", nullable: false),
                    serialized_item_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    defect_type_value_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    description = table.Column<string>(type: "TEXT", nullable: false),
                    detected_at = table.Column<string>(type: "TEXT", nullable: false),
                    source_code = table.Column<string>(type: "TEXT", nullable: false),
                    source_document_line_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    source_inspection_item_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    reported_by_person_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    case_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "OPEN"),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mnt_defect", x => x.id);
                    table.CheckConstraint("ck_mnt_defect_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_mnt_defect_source_code", "source_code IN ('DUTY_RETURN','INSPECTION','OTHER')");
                    table.CheckConstraint("ck_mnt_defect_source_document_line_id", "(source_code = 'DUTY_RETURN') = (source_document_line_id IS NOT NULL)");
                    table.CheckConstraint("ck_mnt_defect_source_inspection_item_id", "(source_code = 'INSPECTION') = (source_inspection_item_id IS NOT NULL)");
                    table.CheckConstraint("ck_mnt_defect_status_code", "status_code IN ('OPEN','IN_MAINTENANCE','RECTIFIED','NOT_RECTIFIABLE')");
                    table.ForeignKey(
                        name: "fk_mnt_defect_case_id",
                        column: x => x.case_id,
                        principalTable: "mnt_case",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mnt_defect_defect_type_value_id",
                        column: x => x.defect_type_value_id,
                        principalTable: "adm_lookup_value",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mnt_defect_reported_by_person_id",
                        column: x => x.reported_by_person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mnt_defect_serialized_item_id",
                        column: x => x.serialized_item_id,
                        principalTable: "inv_serialized_item",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mnt_defect_source_document_line_id",
                        column: x => x.source_document_line_id,
                        principalTable: "trx_document_line",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mnt_defect_source_inspection_item_id",
                        column: x => x.source_inspection_item_id,
                        principalTable: "mnt_inspection_item",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "mnt_inspection_response",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    inspection_item_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    checklist_item_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    response_code = table.Column<string>(type: "TEXT", nullable: true),
                    response_text = table.Column<string>(type: "TEXT", nullable: true),
                    remarks = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mnt_inspection_response", x => x.id);
                    table.CheckConstraint("ck_mnt_inspection_response_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_mnt_inspection_response_response", "response_code IS NOT NULL OR response_text IS NOT NULL");
                    table.CheckConstraint("ck_mnt_inspection_response_response_code", "response_code IS NULL OR response_code IN ('PASS','FAIL','NA')");
                    table.ForeignKey(
                        name: "fk_mnt_inspection_response_checklist_item_id",
                        column: x => x.checklist_item_id,
                        principalTable: "mnt_checklist_item",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mnt_inspection_response_inspection_item_id",
                        column: x => x.inspection_item_id,
                        principalTable: "mnt_inspection_item",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rec_discrepancy_note",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    discrepancy_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    noted_at = table.Column<string>(type: "TEXT", nullable: false),
                    note_text = table.Column<string>(type: "TEXT", nullable: false),
                    recorded_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rec_discrepancy_note", x => x.id);
                    table.CheckConstraint("ck_rec_discrepancy_note_id_length", "length(id) = 36");
                    table.ForeignKey(
                        name: "fk_rec_discrepancy_note_discrepancy_id",
                        column: x => x.discrepancy_id,
                        principalTable: "rec_discrepancy",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_discrepancy_note_recorded_by_user_id",
                        column: x => x.recorded_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_adm_lookup_list_list_code",
                table: "adm_lookup_list",
                column: "list_code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_adm_lookup_value_lookup_list_id_sort_order",
                table: "adm_lookup_value",
                columns: new[] { "lookup_list_id", "sort_order" });

            migrationBuilder.CreateIndex(
                name: "ux_adm_lookup_value_lookup_list_id_value_code",
                table: "adm_lookup_value",
                columns: new[] { "lookup_list_id", "value_code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_adm_setting_setting_key",
                table: "adm_setting",
                column: "setting_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_adm_term_term_key_language_code",
                table: "adm_term",
                columns: new[] { "term_key", "language_code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_apr_request_status_code_scope_unit_id",
                table: "apr_request",
                columns: new[] { "status_code", "scope_unit_id" });

            migrationBuilder.CreateIndex(
                name: "ix_apr_request_subject_type_subject_id",
                table: "apr_request",
                columns: new[] { "subject_type", "subject_id" });

            migrationBuilder.CreateIndex(
                name: "ux_apr_request_subject_type_subject_id_pending",
                table: "apr_request",
                columns: new[] { "subject_type", "subject_id" },
                unique: true,
                filter: "status_code = 'PENDING'");

            migrationBuilder.CreateIndex(
                name: "ix_apr_request_step_decided_by_user_id",
                table: "apr_request_step",
                column: "decided_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ux_apr_request_step_request_id_step_no",
                table: "apr_request_step",
                columns: new[] { "request_id", "step_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_apr_rule_action_code",
                table: "apr_rule",
                column: "action_code");

            migrationBuilder.CreateIndex(
                name: "ux_apr_rule_step_rule_id_step_no",
                table: "apr_rule_step",
                columns: new[] { "rule_id", "step_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_asg_assignment_person_id",
                table: "asg_assignment",
                column: "person_id");

            migrationBuilder.CreateIndex(
                name: "ix_asg_assignment_status_code_expected_end_date",
                table: "asg_assignment",
                columns: new[] { "status_code", "expected_end_date" });

            migrationBuilder.CreateIndex(
                name: "ix_asg_assignment_team_id",
                table: "asg_assignment",
                column: "team_id");

            migrationBuilder.CreateIndex(
                name: "ux_asg_assignment_assignment_number",
                table: "asg_assignment",
                column: "assignment_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_asg_assignment_issue_document_id",
                table: "asg_assignment",
                column: "issue_document_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_aud_entry_actor_user_id_occurred_at",
                table: "aud_entry",
                columns: new[] { "actor_user_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ix_aud_entry_correlation_id",
                table: "aud_entry",
                column: "correlation_id");

            migrationBuilder.CreateIndex(
                name: "ix_aud_entry_occurred_at",
                table: "aud_entry",
                column: "occurred_at");

            migrationBuilder.CreateIndex(
                name: "ix_aud_entry_table_name_record_id",
                table: "aud_entry",
                columns: new[] { "table_name", "record_id" });

            migrationBuilder.CreateIndex(
                name: "ix_aud_security_event_event_type_code_occurred_at",
                table: "aud_security_event",
                columns: new[] { "event_type_code", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ix_aud_security_event_occurred_at",
                table: "aud_security_event",
                column: "occurred_at");

            migrationBuilder.CreateIndex(
                name: "ix_idn_notification_created_at",
                table: "idn_notification",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ux_idn_notification_dedupe_key",
                table: "idn_notification",
                column: "dedupe_key",
                unique: true,
                filter: "dedupe_key IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_idn_notification_recipient_user_id_read_at",
                table: "idn_notification_recipient",
                columns: new[] { "user_id", "read_at" });

            migrationBuilder.CreateIndex(
                name: "ux_idn_permission_permission_code",
                table: "idn_permission",
                column: "permission_code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_idn_role_role_code",
                table: "idn_role",
                column: "role_code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_idn_user_is_system",
                table: "idn_user",
                column: "is_system",
                unique: true,
                filter: "is_system = 1");

            migrationBuilder.CreateIndex(
                name: "ux_idn_user_person_id",
                table: "idn_user",
                column: "person_id",
                unique: true,
                filter: "person_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_idn_user_username",
                table: "idn_user",
                column: "username",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_idn_user_role_user_id",
                table: "idn_user_role",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ux_idn_user_role_user_id_role_id_scope_unit_id_valid_from",
                table: "idn_user_role",
                columns: new[] { "user_id", "role_id", "scope_unit_id", "valid_from" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_inv_authorization_unit_id_item_type_id_effective_from",
                table: "inv_authorization",
                columns: new[] { "unit_id", "item_type_id", "effective_from" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_inv_holding_assigned_person_id",
                table: "inv_holding",
                column: "assigned_person_id");

            migrationBuilder.CreateIndex(
                name: "ix_inv_holding_assigned_team_id",
                table: "inv_holding",
                column: "assigned_team_id");

            migrationBuilder.CreateIndex(
                name: "ix_inv_holding_lot_id",
                table: "inv_holding",
                column: "lot_id");

            migrationBuilder.CreateIndex(
                name: "ix_inv_holding_owner_unit_id",
                table: "inv_holding",
                column: "owner_unit_id");

            migrationBuilder.CreateIndex(
                name: "ix_inv_holding_store_id_presence_code",
                table: "inv_holding",
                columns: new[] { "store_id", "presence_code" });

            migrationBuilder.CreateIndex(
                name: "ux_inv_holding_serialized_item_id",
                table: "inv_holding",
                column: "serialized_item_id",
                unique: true,
                filter: "serialized_item_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_inv_item_category_parent_category_id",
                table: "inv_item_category",
                column: "parent_category_id");

            migrationBuilder.CreateIndex(
                name: "ux_inv_item_category_category_code",
                table: "inv_item_category",
                column: "category_code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_inv_item_identifier_identifier_type_value_id_identifier_value",
                table: "inv_item_identifier",
                columns: new[] { "identifier_type_value_id", "identifier_value" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_inv_item_identifier_serialized_item_id_identifier_type_value_id",
                table: "inv_item_identifier",
                columns: new[] { "serialized_item_id", "identifier_type_value_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_inv_item_type_item_code",
                table: "inv_item_type",
                column: "item_code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_inv_lot_expiry_date",
                table: "inv_lot",
                column: "expiry_date");

            migrationBuilder.CreateIndex(
                name: "ux_inv_lot_item_type_id_lot_number",
                table: "inv_lot",
                columns: new[] { "item_type_id", "lot_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_inv_serialized_item_charge_status_code",
                table: "inv_serialized_item",
                column: "charge_status_code");

            migrationBuilder.CreateIndex(
                name: "ix_inv_serialized_item_serviceability_code",
                table: "inv_serialized_item",
                column: "serviceability_code");

            migrationBuilder.CreateIndex(
                name: "ux_inv_serialized_item_item_type_id_serial_number",
                table: "inv_serialized_item",
                columns: new[] { "item_type_id", "serial_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_mnt_case_status_code",
                table: "mnt_case",
                column: "status_code");

            migrationBuilder.CreateIndex(
                name: "ux_mnt_case_case_number",
                table: "mnt_case",
                column: "case_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_mnt_case_serialized_item_id_open",
                table: "mnt_case",
                column: "serialized_item_id",
                unique: true,
                filter: "status_code IN ('OPEN','IN_PROGRESS','AWAITING_APPROVAL')");

            migrationBuilder.CreateIndex(
                name: "ix_mnt_case_entry_case_id_entry_at",
                table: "mnt_case_entry",
                columns: new[] { "case_id", "entry_at" });

            migrationBuilder.CreateIndex(
                name: "ux_mnt_checklist_item_template_id_item_no",
                table: "mnt_checklist_item",
                columns: new[] { "template_id", "item_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_mnt_checklist_template_inspection_type_id_status_code",
                table: "mnt_checklist_template",
                columns: new[] { "inspection_type_id", "status_code" });

            migrationBuilder.CreateIndex(
                name: "ux_mnt_checklist_template_template_code_version_no",
                table: "mnt_checklist_template",
                columns: new[] { "template_code", "version_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_mnt_defect_case_id",
                table: "mnt_defect",
                column: "case_id");

            migrationBuilder.CreateIndex(
                name: "ix_mnt_defect_serialized_item_id",
                table: "mnt_defect",
                column: "serialized_item_id");

            migrationBuilder.CreateIndex(
                name: "ix_mnt_defect_status_code",
                table: "mnt_defect",
                column: "status_code");

            migrationBuilder.CreateIndex(
                name: "ux_mnt_defect_defect_number",
                table: "mnt_defect",
                column: "defect_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_mnt_inspection_schedule_id",
                table: "mnt_inspection",
                column: "schedule_id");

            migrationBuilder.CreateIndex(
                name: "ix_mnt_inspection_status_code",
                table: "mnt_inspection",
                column: "status_code");

            migrationBuilder.CreateIndex(
                name: "ix_mnt_inspection_unit_id_inspected_at",
                table: "mnt_inspection",
                columns: new[] { "unit_id", "inspected_at" });

            migrationBuilder.CreateIndex(
                name: "ux_mnt_inspection_inspection_number",
                table: "mnt_inspection",
                column: "inspection_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_mnt_inspection_item_serialized_item_id",
                table: "mnt_inspection_item",
                column: "serialized_item_id");

            migrationBuilder.CreateIndex(
                name: "ux_mnt_inspection_item_inspection_id_lot_id",
                table: "mnt_inspection_item",
                columns: new[] { "inspection_id", "lot_id" },
                unique: true,
                filter: "lot_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_mnt_inspection_item_inspection_id_serialized_item_id",
                table: "mnt_inspection_item",
                columns: new[] { "inspection_id", "serialized_item_id" },
                unique: true,
                filter: "serialized_item_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_mnt_inspection_response_inspection_item_id_checklist_item_id",
                table: "mnt_inspection_response",
                columns: new[] { "inspection_item_id", "checklist_item_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_mnt_inspection_type_type_code",
                table: "mnt_inspection_type",
                column: "type_code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_mnt_schedule_is_active_next_due_date",
                table: "mnt_schedule",
                columns: new[] { "is_active", "next_due_date" });

            migrationBuilder.CreateIndex(
                name: "ux_org_appointment_unit_id_appointment_code",
                table: "org_appointment",
                columns: new[] { "unit_id", "appointment_code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_org_level_type_level_code",
                table: "org_level_type",
                column: "level_code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_org_location_location_code",
                table: "org_location",
                column: "location_code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_org_store_location_id",
                table: "org_store",
                column: "location_id");

            migrationBuilder.CreateIndex(
                name: "ix_org_store_unit_id",
                table: "org_store",
                column: "unit_id");

            migrationBuilder.CreateIndex(
                name: "ux_org_store_store_code",
                table: "org_store",
                column: "store_code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_org_unit_level_type_id",
                table: "org_unit",
                column: "level_type_id");

            migrationBuilder.CreateIndex(
                name: "ix_org_unit_parent_unit_id",
                table: "org_unit",
                column: "parent_unit_id");

            migrationBuilder.CreateIndex(
                name: "ux_org_unit_unit_code",
                table: "org_unit",
                column: "unit_code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_per_appointment_holding_appointment_id_from_date",
                table: "per_appointment_holding",
                columns: new[] { "appointment_id", "from_date" });

            migrationBuilder.CreateIndex(
                name: "ix_per_appointment_holding_person_id",
                table: "per_appointment_holding",
                column: "person_id");

            migrationBuilder.CreateIndex(
                name: "ix_per_flag_person_id_open",
                table: "per_flag",
                column: "person_id",
                filter: "cleared_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_per_person_full_name",
                table: "per_person",
                column: "full_name");

            migrationBuilder.CreateIndex(
                name: "ux_per_person_personnel_number",
                table: "per_person",
                column: "personnel_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_per_posting_person_id_from_date",
                table: "per_posting",
                columns: new[] { "person_id", "from_date" });

            migrationBuilder.CreateIndex(
                name: "ix_per_posting_unit_id_to_date",
                table: "per_posting",
                columns: new[] { "unit_id", "to_date" });

            migrationBuilder.CreateIndex(
                name: "ux_per_team_unit_id_team_code",
                table: "per_team",
                columns: new[] { "unit_id", "team_code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_per_team_member_person_id",
                table: "per_team_member",
                column: "person_id");

            migrationBuilder.CreateIndex(
                name: "ux_per_team_member_team_id_person_id_from_date",
                table: "per_team_member",
                columns: new[] { "team_id", "person_id", "from_date" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_rec_discrepancy_responsible_person_id",
                table: "rec_discrepancy",
                column: "responsible_person_id");

            migrationBuilder.CreateIndex(
                name: "ix_rec_discrepancy_serialized_item_id",
                table: "rec_discrepancy",
                column: "serialized_item_id");

            migrationBuilder.CreateIndex(
                name: "ix_rec_discrepancy_status_code_unit_id",
                table: "rec_discrepancy",
                columns: new[] { "status_code", "unit_id" });

            migrationBuilder.CreateIndex(
                name: "ux_rec_discrepancy_discrepancy_number",
                table: "rec_discrepancy",
                column: "discrepancy_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_rec_discrepancy_note_discrepancy_id_noted_at",
                table: "rec_discrepancy_note",
                columns: new[] { "discrepancy_id", "noted_at" });

            migrationBuilder.CreateIndex(
                name: "ix_rec_verification_unit_id_started_at",
                table: "rec_verification",
                columns: new[] { "unit_id", "started_at" });

            migrationBuilder.CreateIndex(
                name: "ux_rec_verification_verification_number",
                table: "rec_verification",
                column: "verification_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_rpt_generated_report_generated_at",
                table: "rpt_generated_report",
                column: "generated_at");

            migrationBuilder.CreateIndex(
                name: "ix_rpt_generated_report_report_code_unit_id_as_of_at",
                table: "rpt_generated_report",
                columns: new[] { "report_code", "unit_id", "as_of_at" });

            migrationBuilder.CreateIndex(
                name: "ux_trx_accounting_period_unit_id_start_date",
                table: "trx_accounting_period",
                columns: new[] { "unit_id", "start_date" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_trx_document_approval_request_id",
                table: "trx_document",
                column: "approval_request_id");

            migrationBuilder.CreateIndex(
                name: "ix_trx_document_corrects_document_id",
                table: "trx_document",
                column: "corrects_document_id");

            migrationBuilder.CreateIndex(
                name: "ix_trx_document_document_kind_code_effective_at",
                table: "trx_document",
                columns: new[] { "document_kind_code", "effective_at" });

            migrationBuilder.CreateIndex(
                name: "ix_trx_document_status_code",
                table: "trx_document",
                column: "status_code");

            migrationBuilder.CreateIndex(
                name: "ix_trx_document_unit_id_effective_at",
                table: "trx_document",
                columns: new[] { "unit_id", "effective_at" });

            migrationBuilder.CreateIndex(
                name: "ux_trx_document_document_number",
                table: "trx_document",
                column: "document_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_trx_document_reverses_document_id",
                table: "trx_document",
                column: "reverses_document_id",
                unique: true,
                filter: "reverses_document_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_trx_document_line_lot_id",
                table: "trx_document_line",
                column: "lot_id");

            migrationBuilder.CreateIndex(
                name: "ix_trx_document_line_person_id",
                table: "trx_document_line",
                column: "person_id");

            migrationBuilder.CreateIndex(
                name: "ix_trx_document_line_related_line_id",
                table: "trx_document_line",
                column: "related_line_id");

            migrationBuilder.CreateIndex(
                name: "ix_trx_document_line_serialized_item_id",
                table: "trx_document_line",
                column: "serialized_item_id");

            migrationBuilder.CreateIndex(
                name: "ux_trx_document_line_document_id_line_no",
                table: "trx_document_line",
                columns: new[] { "document_id", "line_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_trx_document_series_unit_id_document_kind_code_calendar_year",
                table: "trx_document_series",
                columns: new[] { "unit_id", "document_kind_code", "calendar_year" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_trx_ledger_entry_document_id",
                table: "trx_ledger_entry",
                column: "document_id");

            migrationBuilder.CreateIndex(
                name: "ix_trx_ledger_entry_item_type_id_effective_at",
                table: "trx_ledger_entry",
                columns: new[] { "item_type_id", "effective_at" });

            migrationBuilder.CreateIndex(
                name: "ix_trx_ledger_entry_lot_id",
                table: "trx_ledger_entry",
                column: "lot_id");

            migrationBuilder.CreateIndex(
                name: "ix_trx_ledger_entry_serialized_item_id_effective_at",
                table: "trx_ledger_entry",
                columns: new[] { "serialized_item_id", "effective_at" });

            migrationBuilder.CreateIndex(
                name: "ix_trx_ledger_entry_store_id_effective_at",
                table: "trx_ledger_entry",
                columns: new[] { "store_id", "effective_at" });

            // Triggers and expression indexes (DATABASE_DESIGN §6), frozen as of this migration.
            InitialSchemaObjects.Apply(migrationBuilder);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Deliberately not reversible: dropping the initial schema would destroy every
            // accountability record. To go back, restore a verified backup (DATABASE_DESIGN §11).
            throw new InvalidOperationException(
                "The initial schema cannot be rolled back; restore a verified backup instead.");
        }
    }
}
