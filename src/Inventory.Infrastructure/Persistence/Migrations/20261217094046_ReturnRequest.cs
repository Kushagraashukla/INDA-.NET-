using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReturnRequest : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "dmd_return_request",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    return_number = table.Column<string>(type: "TEXT", nullable: false),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    person_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    reason_value_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    reason_reference = table.Column<string>(type: "TEXT", nullable: true),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "REQUESTED"),
                    requested_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    requested_at = table.Column<string>(type: "TEXT", nullable: false),
                    presented_at = table.Column<string>(type: "TEXT", nullable: true),
                    received_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    received_at = table.Column<string>(type: "TEXT", nullable: true),
                    verified_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    verified_at = table.Column<string>(type: "TEXT", nullable: true),
                    soldier_acknowledged_at = table.Column<string>(type: "TEXT", nullable: true),
                    accounted_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    accounted_at = table.Column<string>(type: "TEXT", nullable: true),
                    closed_at = table.Column<string>(type: "TEXT", nullable: true),
                    remarks = table.Column<string>(type: "TEXT", nullable: true),
                    cancel_reason = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dmd_return_request", x => x.id);
                    table.CheckConstraint("ck_dmd_return_request_accounted_pair", "(accounted_by_user_id IS NULL) = (accounted_at IS NULL)");
                    table.CheckConstraint("ck_dmd_return_request_accounted_status_time", "status_code <> 'ACCOUNTED' OR accounted_at IS NOT NULL");
                    table.CheckConstraint("ck_dmd_return_request_cancelled_has_reason", "status_code <> 'CANCELLED' OR cancel_reason IS NOT NULL");
                    table.CheckConstraint("ck_dmd_return_request_closed_status_time", "status_code <> 'CLOSED' OR closed_at IS NOT NULL");
                    table.CheckConstraint("ck_dmd_return_request_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_dmd_return_request_presented_order", "presented_at IS NULL OR presented_at >= requested_at");
                    table.CheckConstraint("ck_dmd_return_request_presented_status_time", "status_code <> 'PRESENTED' OR presented_at IS NOT NULL");
                    table.CheckConstraint("ck_dmd_return_request_received_order", "received_at IS NULL OR (presented_at IS NOT NULL AND received_at >= presented_at)");
                    table.CheckConstraint("ck_dmd_return_request_received_pair", "(received_by_user_id IS NULL) = (received_at IS NULL)");
                    table.CheckConstraint("ck_dmd_return_request_received_status_time", "status_code <> 'RECEIVED' OR received_at IS NOT NULL");
                    table.CheckConstraint("ck_dmd_return_request_receiver_not_verifier", "verified_by_user_id IS NULL OR received_by_user_id IS NULL OR verified_by_user_id <> received_by_user_id");
                    table.CheckConstraint("ck_dmd_return_request_return_number_not_blank", "length(trim(return_number)) > 0");
                    table.CheckConstraint("ck_dmd_return_request_status_code", "status_code IN ('REQUESTED','PRESENTED','RECEIVED','VERIFIED','ACKNOWLEDGED','ACCOUNTED','CLOSED','CANCELLED')");
                    table.CheckConstraint("ck_dmd_return_request_verified_order", "verified_at IS NULL OR (received_at IS NOT NULL AND verified_at >= received_at)");
                    table.CheckConstraint("ck_dmd_return_request_verified_pair", "(verified_by_user_id IS NULL) = (verified_at IS NULL)");
                    table.CheckConstraint("ck_dmd_return_request_verified_status_time", "status_code <> 'VERIFIED' OR verified_at IS NOT NULL");
                    table.ForeignKey(
                        name: "fk_dmd_return_request_accounted_by_user_id",
                        column: x => x.accounted_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_return_request_person_id",
                        column: x => x.person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_return_request_reason_value_id",
                        column: x => x.reason_value_id,
                        principalTable: "adm_lookup_value",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_return_request_received_by_user_id",
                        column: x => x.received_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_return_request_requested_by_user_id",
                        column: x => x.requested_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_return_request_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_return_request_verified_by_user_id",
                        column: x => x.verified_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "dmd_return_line",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    request_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    issue_line_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    expected_quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    received_quantity = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 0),
                    received_serial_number = table.Column<string>(type: "TEXT", nullable: true),
                    line_status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "EXPECTED"),
                    condition_value_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    return_document_line_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dmd_return_line", x => x.id);
                    table.CheckConstraint("ck_dmd_return_line_expected_has_none_received", "line_status_code <> 'EXPECTED' OR received_quantity = 0");
                    table.CheckConstraint("ck_dmd_return_line_expected_quantity_positive", "expected_quantity > 0");
                    table.CheckConstraint("ck_dmd_return_line_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_dmd_return_line_line_status_code", "line_status_code IN ('EXPECTED','RECEIVED','POSTED','CANCELLED')");
                    table.CheckConstraint("ck_dmd_return_line_posted_has_return_line", "line_status_code <> 'POSTED' OR return_document_line_id IS NOT NULL");
                    table.CheckConstraint("ck_dmd_return_line_received_or_posted_has_quantity", "line_status_code NOT IN ('RECEIVED','POSTED') OR received_quantity > 0");
                    table.CheckConstraint("ck_dmd_return_line_received_quantity_range", "received_quantity >= 0 AND received_quantity <= expected_quantity");
                    table.ForeignKey(
                        name: "fk_dmd_return_line_condition_value_id",
                        column: x => x.condition_value_id,
                        principalTable: "adm_lookup_value",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_return_line_issue_line_id",
                        column: x => x.issue_line_id,
                        principalTable: "trx_document_line",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_return_line_request_id",
                        column: x => x.request_id,
                        principalTable: "dmd_return_request",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_return_line_return_document_line_id",
                        column: x => x.return_document_line_id,
                        principalTable: "trx_document_line",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_dmd_return_line_request_id",
                table: "dmd_return_line",
                column: "request_id");

            migrationBuilder.CreateIndex(
                name: "ux_dmd_return_line_open_issue_line",
                table: "dmd_return_line",
                column: "issue_line_id",
                unique: true,
                filter: "line_status_code IN ('EXPECTED','RECEIVED')");

            migrationBuilder.CreateIndex(
                name: "ux_dmd_return_line_request_id_issue_line_id",
                table: "dmd_return_line",
                columns: new[] { "request_id", "issue_line_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_dmd_return_line_return_document_line_id",
                table: "dmd_return_line",
                column: "return_document_line_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_dmd_return_request_person_id_status_code",
                table: "dmd_return_request",
                columns: new[] { "person_id", "status_code" });

            migrationBuilder.CreateIndex(
                name: "ix_dmd_return_request_unit_id_status_code",
                table: "dmd_return_request",
                columns: new[] { "unit_id", "status_code" });

            migrationBuilder.CreateIndex(
                name: "ux_dmd_return_request_return_number",
                table: "dmd_return_request",
                column: "return_number",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "dmd_return_line");

            migrationBuilder.DropTable(
                name: "dmd_return_request");
        }
    }
}
