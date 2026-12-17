using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DutyIssueReturn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "dmd_duty_day_close",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    duty_date = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    closed_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    closed_at = table.Column<string>(type: "TEXT", nullable: false),
                    total_issue_lines = table.Column<int>(type: "INTEGER", nullable: false),
                    returned_lines = table.Column<int>(type: "INTEGER", nullable: false),
                    outstanding_lines = table.Column<int>(type: "INTEGER", nullable: false),
                    handover_lines = table.Column<int>(type: "INTEGER", nullable: false),
                    damaged_lines = table.Column<int>(type: "INTEGER", nullable: false),
                    exception_count = table.Column<int>(type: "INTEGER", nullable: false),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "CLOSED"),
                    summary = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dmd_duty_day_close", x => x.id);
                    table.CheckConstraint("ck_dmd_duty_day_close_counts", "total_issue_lines >= 0 AND returned_lines >= 0 AND outstanding_lines >= 0 AND handover_lines >= 0 AND damaged_lines >= 0 AND exception_count >= 0");
                    table.CheckConstraint("ck_dmd_duty_day_close_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_dmd_duty_day_close_status_code", "status_code IN ('CLOSED')");
                    table.ForeignKey(
                        name: "fk_dmd_duty_day_close_closed_by_user_id",
                        column: x => x.closed_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_duty_day_close_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "dmd_duty_indent",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    indent_number = table.Column<string>(type: "TEXT", nullable: false),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    activity_type_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "DUTY"),
                    duty_reference = table.Column<string>(type: "TEXT", nullable: false),
                    expected_issue_at = table.Column<string>(type: "TEXT", nullable: false),
                    expected_return_at = table.Column<string>(type: "TEXT", nullable: true),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "DRAFT"),
                    raised_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    created_at = table.Column<string>(type: "TEXT", nullable: false),
                    submitted_at = table.Column<string>(type: "TEXT", nullable: true),
                    approval_request_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    authority_reference = table.Column<string>(type: "TEXT", nullable: true),
                    decision_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    decision_at = table.Column<string>(type: "TEXT", nullable: true),
                    decision_reason = table.Column<string>(type: "TEXT", nullable: true),
                    cancel_reason = table.Column<string>(type: "TEXT", nullable: true),
                    remarks = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dmd_duty_indent", x => x.id);
                    table.CheckConstraint("ck_dmd_duty_indent_activity_type_code", "activity_type_code IN ('DUTY','PARADE','TRAINING')");
                    table.CheckConstraint("ck_dmd_duty_indent_duty_reference", "length(trim(duty_reference)) > 0");
                    table.CheckConstraint("ck_dmd_duty_indent_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_dmd_duty_indent_status_code", "status_code IN ('DRAFT','RAISED','APPROVED','RETURNED','REJECTED','CANCELLED','COMPLETED')");
                    table.CheckConstraint("ck_dmd_duty_indent_submitted", "status_code = 'DRAFT' OR submitted_at IS NOT NULL OR status_code = 'CANCELLED'");
                    table.ForeignKey(
                        name: "fk_dmd_duty_indent_approval_request_id",
                        column: x => x.approval_request_id,
                        principalTable: "apr_request",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_duty_indent_decision_by_user_id",
                        column: x => x.decision_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_duty_indent_raised_by_user_id",
                        column: x => x.raised_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_duty_indent_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "dmd_duty_indent_line",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    indent_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    line_no = table.Column<int>(type: "INTEGER", nullable: false),
                    item_type_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    person_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    requested_quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    approved_quantity = table.Column<int>(type: "INTEGER", nullable: true),
                    activity_description = table.Column<string>(type: "TEXT", nullable: true),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "OPEN"),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dmd_duty_indent_line", x => x.id);
                    table.CheckConstraint("ck_dmd_duty_indent_line_approved_quantity", "approved_quantity IS NULL OR (approved_quantity >= 0 AND approved_quantity <= requested_quantity)");
                    table.CheckConstraint("ck_dmd_duty_indent_line_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_dmd_duty_indent_line_requested_quantity", "requested_quantity > 0");
                    table.CheckConstraint("ck_dmd_duty_indent_line_status_code", "status_code IN ('OPEN','FULFILLED','CANCELLED')");
                    table.ForeignKey(
                        name: "fk_dmd_duty_indent_line_indent_id",
                        column: x => x.indent_id,
                        principalTable: "dmd_duty_indent",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_duty_indent_line_item_type_id",
                        column: x => x.item_type_id,
                        principalTable: "inv_item_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_duty_indent_line_person_id",
                        column: x => x.person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "dmd_duty_issue_line",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    indent_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    indent_line_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    item_type_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    person_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    serialized_item_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    lot_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    returned_quantity = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 0),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "PREPARED"),
                    issue_document_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    issue_document_line_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    prepared_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    prepared_at = table.Column<string>(type: "TEXT", nullable: false),
                    verified_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    verified_at = table.Column<string>(type: "TEXT", nullable: true),
                    verify_remarks = table.Column<string>(type: "TEXT", nullable: true),
                    issued_at = table.Column<string>(type: "TEXT", nullable: true),
                    acknowledged_person_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    acknowledgement_recorded_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    acknowledged_at = table.Column<string>(type: "TEXT", nullable: true),
                    return_document_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    return_document_line_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    return_serialized_item_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    return_quantity = table.Column<int>(type: "INTEGER", nullable: true),
                    returned_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    returned_at = table.Column<string>(type: "TEXT", nullable: true),
                    return_verified_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    return_verified_at = table.Column<string>(type: "TEXT", nullable: true),
                    return_condition_code = table.Column<string>(type: "TEXT", nullable: true),
                    condition_remarks = table.Column<string>(type: "TEXT", nullable: true),
                    defect_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    mismatch_serial_number = table.Column<string>(type: "TEXT", nullable: true),
                    mismatch_at = table.Column<string>(type: "TEXT", nullable: true),
                    mismatch_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    mismatch_count = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 0),
                    disposition_code = table.Column<string>(type: "TEXT", nullable: true),
                    disposition_reason = table.Column<string>(type: "TEXT", nullable: true),
                    discrepancy_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    day_close_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    reject_reason = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dmd_duty_issue_line", x => x.id);
                    table.CheckConstraint("ck_dmd_duty_issue_line_disposition_code", "disposition_code IS NULL OR disposition_code IN ('RETURNED','INTERIM_HANDOVER','OUTSTANDING_WITH_REASON','DAMAGED','DISCREPANCY','CANCELLED_NO_SHOW')");
                    table.CheckConstraint("ck_dmd_duty_issue_line_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_dmd_duty_issue_line_item", "(serialized_item_id IS NOT NULL AND lot_id IS NULL AND quantity = 1) OR serialized_item_id IS NULL");
                    table.CheckConstraint("ck_dmd_duty_issue_line_maker_checker", "verified_by_user_id IS NULL OR verified_by_user_id <> prepared_by_user_id");
                    table.CheckConstraint("ck_dmd_duty_issue_line_quantity", "quantity > 0 AND returned_quantity >= 0 AND returned_quantity <= quantity");
                    table.CheckConstraint("ck_dmd_duty_issue_line_return_condition_code", "return_condition_code IS NULL OR return_condition_code IN ('SERVICEABLE','DEFECT_REPORTED')");
                    table.CheckConstraint("ck_dmd_duty_issue_line_return_maker_checker", "return_verified_by_user_id IS NULL OR return_verified_by_user_id <> returned_by_user_id");
                    table.CheckConstraint("ck_dmd_duty_issue_line_status_code", "status_code IN ('PREPARED','REJECTED','VERIFIED','ISSUED','HANDED_OVER','RETURN_PREPARED','RETURNED','CANCELLED')");
                    table.CheckConstraint("ck_dmd_duty_issue_line_verified", "status_code IN ('PREPARED','REJECTED','CANCELLED') OR verified_by_user_id IS NOT NULL");
                    table.ForeignKey(
                        name: "fk_dmd_duty_issue_line_acknowledged_person_id",
                        column: x => x.acknowledged_person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_duty_issue_line_acknowledgement_recorded_by_user_id",
                        column: x => x.acknowledgement_recorded_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_duty_issue_line_day_close_id",
                        column: x => x.day_close_id,
                        principalTable: "dmd_duty_day_close",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_duty_issue_line_defect_id",
                        column: x => x.defect_id,
                        principalTable: "mnt_defect",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_duty_issue_line_discrepancy_id",
                        column: x => x.discrepancy_id,
                        principalTable: "rec_discrepancy",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_duty_issue_line_indent_id",
                        column: x => x.indent_id,
                        principalTable: "dmd_duty_indent",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_duty_issue_line_indent_line_id",
                        column: x => x.indent_line_id,
                        principalTable: "dmd_duty_indent_line",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_duty_issue_line_issue_document_id",
                        column: x => x.issue_document_id,
                        principalTable: "trx_document",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_duty_issue_line_issue_document_line_id",
                        column: x => x.issue_document_line_id,
                        principalTable: "trx_document_line",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_duty_issue_line_item_type_id",
                        column: x => x.item_type_id,
                        principalTable: "inv_item_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_duty_issue_line_lot_id",
                        column: x => x.lot_id,
                        principalTable: "inv_lot",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_duty_issue_line_mismatch_by_user_id",
                        column: x => x.mismatch_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_duty_issue_line_person_id",
                        column: x => x.person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_duty_issue_line_prepared_by_user_id",
                        column: x => x.prepared_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_duty_issue_line_return_document_id",
                        column: x => x.return_document_id,
                        principalTable: "trx_document",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_duty_issue_line_return_document_line_id",
                        column: x => x.return_document_line_id,
                        principalTable: "trx_document_line",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_duty_issue_line_return_serialized_item_id",
                        column: x => x.return_serialized_item_id,
                        principalTable: "inv_serialized_item",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_duty_issue_line_return_verified_by_user_id",
                        column: x => x.return_verified_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_duty_issue_line_returned_by_user_id",
                        column: x => x.returned_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_duty_issue_line_serialized_item_id",
                        column: x => x.serialized_item_id,
                        principalTable: "inv_serialized_item",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_duty_issue_line_verified_by_user_id",
                        column: x => x.verified_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "dmd_duty_handover",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    issue_line_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    serialized_item_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    lot_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    from_person_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    to_person_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    handover_at = table.Column<string>(type: "TEXT", nullable: false),
                    reason = table.Column<string>(type: "TEXT", nullable: false),
                    recorded_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    recorded_at = table.Column<string>(type: "TEXT", nullable: false),
                    verified_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    verified_at = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dmd_duty_handover", x => x.id);
                    table.CheckConstraint("ck_dmd_duty_handover_different_people", "from_person_id <> to_person_id");
                    table.CheckConstraint("ck_dmd_duty_handover_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_dmd_duty_handover_maker_checker", "verified_by_user_id IS NULL OR verified_by_user_id <> recorded_by_user_id");
                    table.CheckConstraint("ck_dmd_duty_handover_reason", "length(trim(reason)) > 0");
                    table.ForeignKey(
                        name: "fk_dmd_duty_handover_from_person_id",
                        column: x => x.from_person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_duty_handover_issue_line_id",
                        column: x => x.issue_line_id,
                        principalTable: "dmd_duty_issue_line",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_duty_handover_lot_id",
                        column: x => x.lot_id,
                        principalTable: "inv_lot",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_duty_handover_recorded_by_user_id",
                        column: x => x.recorded_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_duty_handover_serialized_item_id",
                        column: x => x.serialized_item_id,
                        principalTable: "inv_serialized_item",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_duty_handover_to_person_id",
                        column: x => x.to_person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_duty_handover_verified_by_user_id",
                        column: x => x.verified_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_dmd_duty_day_close_unit_id_duty_date",
                table: "dmd_duty_day_close",
                columns: new[] { "unit_id", "duty_date" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_dmd_duty_handover_issue_line_id",
                table: "dmd_duty_handover",
                column: "issue_line_id");

            migrationBuilder.CreateIndex(
                name: "ix_dmd_duty_indent_unit_id_status_code",
                table: "dmd_duty_indent",
                columns: new[] { "unit_id", "status_code" });

            migrationBuilder.CreateIndex(
                name: "ux_dmd_duty_indent_indent_number",
                table: "dmd_duty_indent",
                column: "indent_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_dmd_duty_indent_line_person_id_item_type_id",
                table: "dmd_duty_indent_line",
                columns: new[] { "person_id", "item_type_id" });

            migrationBuilder.CreateIndex(
                name: "ux_dmd_duty_indent_line_indent_id_line_no",
                table: "dmd_duty_indent_line",
                columns: new[] { "indent_id", "line_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_dmd_duty_issue_line_indent_id",
                table: "dmd_duty_issue_line",
                column: "indent_id");

            migrationBuilder.CreateIndex(
                name: "ix_dmd_duty_issue_line_indent_line_id",
                table: "dmd_duty_issue_line",
                column: "indent_line_id");

            migrationBuilder.CreateIndex(
                name: "ix_dmd_duty_issue_line_issue_document_id",
                table: "dmd_duty_issue_line",
                column: "issue_document_id");

            migrationBuilder.CreateIndex(
                name: "ix_dmd_duty_issue_line_status_code_person_id",
                table: "dmd_duty_issue_line",
                columns: new[] { "status_code", "person_id" });

            migrationBuilder.CreateIndex(
                name: "ux_dmd_duty_issue_line_live_serial",
                table: "dmd_duty_issue_line",
                column: "serialized_item_id",
                unique: true,
                filter: "serialized_item_id IS NOT NULL AND status_code IN ('PREPARED','VERIFIED','ISSUED','HANDED_OVER','RETURN_PREPARED')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "dmd_duty_handover");

            migrationBuilder.DropTable(
                name: "dmd_duty_issue_line");

            migrationBuilder.DropTable(
                name: "dmd_duty_day_close");

            migrationBuilder.DropTable(
                name: "dmd_duty_indent_line");

            migrationBuilder.DropTable(
                name: "dmd_duty_indent");
        }
    }
}
