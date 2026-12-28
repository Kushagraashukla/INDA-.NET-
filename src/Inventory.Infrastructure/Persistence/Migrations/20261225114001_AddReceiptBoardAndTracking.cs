using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReceiptBoardAndTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "serial_policy",
                table: "inv_item_type",
                type: "TEXT",
                nullable: false,
                defaultValue: "REQUIRED");

            migrationBuilder.CreateTable(
                name: "rcp_check_definition",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    check_code = table.Column<string>(type: "TEXT", nullable: false),
                    title = table.Column<string>(type: "TEXT", nullable: false),
                    description = table.Column<string>(type: "TEXT", nullable: true),
                    is_mandatory = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                    sort_order = table.Column<int>(type: "INTEGER", nullable: false),
                    is_active = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                    created_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    created_at = table.Column<string>(type: "TEXT", nullable: false),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rcp_check_definition", x => x.id);
                    table.CheckConstraint("ck_rcp_check_definition_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_rcp_check_definition_is_active", "is_active IN (0,1)");
                    table.CheckConstraint("ck_rcp_check_definition_is_mandatory", "is_mandatory IN (0,1)");
                    table.CheckConstraint("ck_rcp_check_definition_title", "length(trim(title)) > 0");
                    table.ForeignKey(
                        name: "fk_rcp_check_definition_created_by_user_id",
                        column: x => x.created_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rcp_check_definition_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rcp_expected_line_serial",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    line_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    position = table.Column<int>(type: "INTEGER", nullable: false),
                    serial_number = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rcp_expected_line_serial", x => x.id);
                    table.CheckConstraint("ck_rcp_expected_line_serial_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_rcp_expected_line_serial_position", "position > 0");
                    table.CheckConstraint("ck_rcp_expected_line_serial_serial_number", "length(trim(serial_number)) > 0");
                    table.ForeignKey(
                        name: "fk_rcp_expected_line_serial_line_id",
                        column: x => x.line_id,
                        principalTable: "rcp_expected_receipt_line",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rcp_receipt_attachment",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    receipt_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    file_name = table.Column<string>(type: "TEXT", nullable: false),
                    content_type = table.Column<string>(type: "TEXT", nullable: false),
                    size_bytes = table.Column<long>(type: "INTEGER", nullable: false),
                    sha256 = table.Column<string>(type: "TEXT", nullable: false),
                    content = table.Column<byte[]>(type: "BLOB", nullable: false),
                    uploaded_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    uploaded_at = table.Column<string>(type: "TEXT", nullable: false),
                    removed_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    removed_at = table.Column<string>(type: "TEXT", nullable: true),
                    remove_reason = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rcp_receipt_attachment", x => x.id);
                    table.CheckConstraint("ck_rcp_receipt_attachment_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_rcp_receipt_attachment_removed", "(removed_at IS NULL) = (removed_by_user_id IS NULL)");
                    table.CheckConstraint("ck_rcp_receipt_attachment_size", "size_bytes > 0 AND size_bytes <= 10485760");
                    table.ForeignKey(
                        name: "fk_rcp_receipt_attachment_receipt_id",
                        column: x => x.receipt_id,
                        principalTable: "rcp_expected_receipt",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rcp_receipt_attachment_removed_by_user_id",
                        column: x => x.removed_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rcp_receipt_attachment_uploaded_by_user_id",
                        column: x => x.uploaded_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rcp_receipt_check_def",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    receipt_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    definition_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    check_code = table.Column<string>(type: "TEXT", nullable: false),
                    title = table.Column<string>(type: "TEXT", nullable: false),
                    description = table.Column<string>(type: "TEXT", nullable: true),
                    is_mandatory = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                    sort_order = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rcp_receipt_check_def", x => x.id);
                    table.CheckConstraint("ck_rcp_receipt_check_def_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_rcp_receipt_check_def_is_mandatory", "is_mandatory IN (0,1)");
                    table.ForeignKey(
                        name: "fk_rcp_receipt_check_def_definition_id",
                        column: x => x.definition_id,
                        principalTable: "rcp_check_definition",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rcp_receipt_check_def_receipt_id",
                        column: x => x.receipt_id,
                        principalTable: "rcp_expected_receipt",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rcp_check_decision",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    receipt_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    receipt_check_def_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    person_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    result_code = table.Column<string>(type: "TEXT", nullable: false),
                    remarks = table.Column<string>(type: "TEXT", nullable: true),
                    decided_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    decided_at = table.Column<string>(type: "TEXT", nullable: false),
                    version_no = table.Column<int>(type: "INTEGER", nullable: false),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rcp_check_decision", x => x.id);
                    table.CheckConstraint("ck_rcp_check_decision_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_rcp_check_decision_result_code", "result_code IN ('PASS','FAIL','NOT_APPLICABLE')");
                    table.CheckConstraint("ck_rcp_check_decision_version_no", "version_no > 0");
                    table.ForeignKey(
                        name: "fk_rcp_check_decision_decided_by_user_id",
                        column: x => x.decided_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rcp_check_decision_person_id",
                        column: x => x.person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rcp_check_decision_receipt_check_def_id",
                        column: x => x.receipt_check_def_id,
                        principalTable: "rcp_receipt_check_def",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rcp_check_decision_receipt_id",
                        column: x => x.receipt_id,
                        principalTable: "rcp_expected_receipt",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rcp_check_decision_history",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    decision_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    version_no = table.Column<int>(type: "INTEGER", nullable: false),
                    result_code = table.Column<string>(type: "TEXT", nullable: false),
                    remarks = table.Column<string>(type: "TEXT", nullable: true),
                    decided_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    decided_at = table.Column<string>(type: "TEXT", nullable: false),
                    change_kind = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rcp_check_decision_history", x => x.id);
                    table.CheckConstraint("ck_rcp_check_decision_history_change_kind", "change_kind IN ('RECORDED','EDITED')");
                    table.CheckConstraint("ck_rcp_check_decision_history_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_rcp_check_decision_history_result_code", "result_code IN ('PASS','FAIL','NOT_APPLICABLE')");
                    table.ForeignKey(
                        name: "fk_rcp_check_decision_history_decided_by_user_id",
                        column: x => x.decided_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rcp_check_decision_history_decision_id",
                        column: x => x.decision_id,
                        principalTable: "rcp_check_decision",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_rcp_check_decision_receipt_id",
                table: "rcp_check_decision",
                column: "receipt_id");

            migrationBuilder.CreateIndex(
                name: "ux_rcp_check_decision_receipt_check_def_id_person_id",
                table: "rcp_check_decision",
                columns: new[] { "receipt_check_def_id", "person_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_rcp_check_decision_history_decision_id_version_no",
                table: "rcp_check_decision_history",
                columns: new[] { "decision_id", "version_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_rcp_check_definition_unit_id_check_code",
                table: "rcp_check_definition",
                columns: new[] { "unit_id", "check_code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_rcp_expected_line_serial_line_id_position",
                table: "rcp_expected_line_serial",
                columns: new[] { "line_id", "position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_rcp_expected_line_serial_line_id_serial_number",
                table: "rcp_expected_line_serial",
                columns: new[] { "line_id", "serial_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_rcp_receipt_attachment_receipt_id",
                table: "rcp_receipt_attachment",
                column: "receipt_id");

            migrationBuilder.CreateIndex(
                name: "ux_rcp_receipt_check_def_receipt_id_check_code",
                table: "rcp_receipt_check_def",
                columns: new[] { "receipt_id", "check_code" },
                unique: true);

            // ---- Triggers of the new tables (same wording as SchemaSql). Created here because the tables are new: no existing table is rebuilt.
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_rcp_check_definition_no_delete BEFORE DELETE ON rcp_check_definition
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'rcp_check_definition: record cannot be deleted; deactivate or cancel it instead');
                END;
                """);
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_rcp_receipt_check_def_no_delete BEFORE DELETE ON rcp_receipt_check_def
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'rcp_receipt_check_def: record cannot be deleted; deactivate or cancel it instead');
                END;
                """);
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_rcp_check_decision_no_delete BEFORE DELETE ON rcp_check_decision
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'rcp_check_decision: record cannot be deleted; deactivate or cancel it instead');
                END;
                """);
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_rcp_expected_line_serial_no_delete BEFORE DELETE ON rcp_expected_line_serial
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'rcp_expected_line_serial: record cannot be deleted; deactivate or cancel it instead');
                END;
                """);
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_rcp_receipt_attachment_no_delete BEFORE DELETE ON rcp_receipt_attachment
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'rcp_receipt_attachment: record cannot be deleted; deactivate or cancel it instead');
                END;
                """);
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_rcp_check_decision_history_no_update BEFORE UPDATE ON rcp_check_decision_history
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'rcp_check_decision_history: append-only record cannot be changed or deleted');
                END;
                """);
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_rcp_check_decision_history_no_delete BEFORE DELETE ON rcp_check_decision_history
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'rcp_check_decision_history: append-only record cannot be changed or deleted');
                END;
                """);

            // ---- Existing data. Nothing is deleted or overwritten; every original row (rcp_receipt_check, expected_serials) stays as it was.
            // Item types: a quantity-tracked type has no serial numbers; every serialized type keeps the column default REQUIRED (nothing is guessed).
            migrationBuilder.Sql("UPDATE inv_item_type SET serial_policy = 'NONE' WHERE tracking_mode_code = 'QUANTITY';");

            // Every existing receipt gets the three recommended checks as its own copy, so its history does not depend on later configuration.
            migrationBuilder.Sql("""
                INSERT INTO rcp_receipt_check_def (id, receipt_id, definition_id, check_code, title, description, is_mandatory, sort_order)
                SELECT lower(hex(randomblob(4)))||'-'||lower(hex(randomblob(2)))||'-4'||substr(lower(hex(randomblob(2))),2)||'-'||substr('89ab',abs(random())%4+1,1)||substr(lower(hex(randomblob(2))),2)||'-'||lower(hex(randomblob(6))), r.id, NULL, c.code, c.title, NULL, 1, c.ord
                FROM rcp_expected_receipt r
                CROSS JOIN (SELECT 'DOCUMENTS' AS code, 'Documents' AS title, 1 AS ord
                            UNION ALL SELECT 'CONSIGNOR_AUTHORITY', 'Consignor''s authority', 2
                            UNION ALL SELECT 'PHYSICAL_ITEMS', 'Physical items', 3) c;
                """);

            // The one recorded result per check becomes that member's own decision (only where the recording user is a person on the receipt's board).
            migrationBuilder.Sql("""
                INSERT INTO rcp_check_decision (id, receipt_id, receipt_check_def_id, person_id, result_code, remarks, decided_by_user_id, decided_at, version_no, row_version)
                SELECT lower(hex(randomblob(4)))||'-'||lower(hex(randomblob(2)))||'-4'||substr(lower(hex(randomblob(2))),2)||'-'||substr('89ab',abs(random())%4+1,1)||substr(lower(hex(randomblob(2))),2)||'-'||lower(hex(randomblob(6))), k.receipt_id, d.id, u.person_id, k.result_code, k.remarks, k.checked_by_user_id, k.checked_at, 1, 1
                FROM rcp_receipt_check k
                JOIN rcp_receipt_check_def d ON d.receipt_id = k.receipt_id AND d.check_code = k.check_code
                JOIN idn_user u ON u.id = k.checked_by_user_id
                WHERE u.person_id IS NOT NULL
                  AND EXISTS (SELECT 1 FROM rcp_receipt_board_member m WHERE m.receipt_id = k.receipt_id AND m.person_id = u.person_id);
                """);
            migrationBuilder.Sql("""
                INSERT INTO rcp_check_decision_history (id, decision_id, version_no, result_code, remarks, decided_by_user_id, decided_at, change_kind)
                SELECT lower(hex(randomblob(4)))||'-'||lower(hex(randomblob(2)))||'-4'||substr(lower(hex(randomblob(2))),2)||'-'||substr('89ab',abs(random())%4+1,1)||substr(lower(hex(randomblob(2))),2)||'-'||lower(hex(randomblob(6))), x.id, 1, x.result_code, x.remarks, x.decided_by_user_id, x.decided_at, 'RECORDED'
                FROM rcp_check_decision x;
                """);

            // Expected serials: split only when the separation is unambiguous (comma-separated, no blanks, no spaces/semicolons/line breaks inside a serial,
            // no repeats, no more serials than the quantity). Anything else is left unparsed in expected_serials for a person to correct.
            migrationBuilder.Sql("""
                WITH RECURSIVE split(line_id, pos, token, rest) AS (
                    SELECT id, 0, '', expected_serials || ',' FROM rcp_expected_receipt_line WHERE expected_serials IS NOT NULL AND trim(expected_serials) <> ''
                    UNION ALL
                    SELECT line_id, pos + 1, trim(substr(rest, 1, instr(rest, ',') - 1)), substr(rest, instr(rest, ',') + 1) FROM split WHERE rest <> ''
                ), toks AS (SELECT line_id, pos, token FROM split WHERE pos > 0),
                good AS (
                    SELECT t.line_id FROM toks t JOIN rcp_expected_receipt_line l ON l.id = t.line_id
                    GROUP BY t.line_id, l.expected_quantity
                    HAVING SUM(t.token = '') = 0
                       AND SUM(instr(t.token, ' ') > 0 OR instr(t.token, ';') > 0 OR instr(t.token, char(10)) > 0 OR instr(t.token, char(13)) > 0 OR instr(t.token, char(9)) > 0) = 0
                       AND COUNT(*) = COUNT(DISTINCT lower(t.token))
                       AND COUNT(*) <= l.expected_quantity
                )
                INSERT INTO rcp_expected_line_serial (id, line_id, position, serial_number)
                SELECT lower(hex(randomblob(4)))||'-'||lower(hex(randomblob(2)))||'-4'||substr(lower(hex(randomblob(2))),2)||'-'||substr('89ab',abs(random())%4+1,1)||substr(lower(hex(randomblob(2))),2)||'-'||lower(hex(randomblob(6))), t.line_id, t.pos, t.token FROM toks t WHERE t.line_id IN (SELECT line_id FROM good);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "rcp_check_decision_history");

            migrationBuilder.DropTable(
                name: "rcp_expected_line_serial");

            migrationBuilder.DropTable(
                name: "rcp_receipt_attachment");

            migrationBuilder.DropTable(
                name: "rcp_check_decision");

            migrationBuilder.DropTable(
                name: "rcp_receipt_check_def");

            migrationBuilder.DropTable(
                name: "rcp_check_definition");

// Native DROP COLUMN (no table rebuild): a rebuild would drop the triggers of inv_item_type.
            migrationBuilder.Sql("ALTER TABLE inv_item_type DROP COLUMN serial_policy;");
        }
    }
}
