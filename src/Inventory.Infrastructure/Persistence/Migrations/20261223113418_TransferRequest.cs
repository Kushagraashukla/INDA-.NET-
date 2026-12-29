using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TransferRequest : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "dmd_transfer_request",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    transfer_number = table.Column<string>(type: "TEXT", nullable: false),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    from_store_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    to_store_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    authority_reference = table.Column<string>(type: "TEXT", nullable: false),
                    carrier_name = table.Column<string>(type: "TEXT", nullable: false),
                    is_temporary = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false),
                    expected_return_on = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "RAISED"),
                    requested_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    requested_at = table.Column<string>(type: "TEXT", nullable: false),
                    approved_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    approved_at = table.Column<string>(type: "TEXT", nullable: true),
                    prepared_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    prepared_at = table.Column<string>(type: "TEXT", nullable: true),
                    dispatch_document_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    verified_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    verified_at = table.Column<string>(type: "TEXT", nullable: true),
                    carrier_signed_at = table.Column<string>(type: "TEXT", nullable: true),
                    carrier_recorded_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    carrier_sign_reference = table.Column<string>(type: "TEXT", nullable: true),
                    received_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    received_at = table.Column<string>(type: "TEXT", nullable: true),
                    consignee_name = table.Column<string>(type: "TEXT", nullable: true),
                    receipt_document_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    returns_request_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    brought_back_at = table.Column<string>(type: "TEXT", nullable: true),
                    accounted_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    accounted_at = table.Column<string>(type: "TEXT", nullable: true),
                    closed_at = table.Column<string>(type: "TEXT", nullable: true),
                    remarks = table.Column<string>(type: "TEXT", nullable: true),
                    status_reason = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dmd_transfer_request", x => x.id);
                    table.CheckConstraint("ck_dmd_transfer_request_accounted_pair", "(accounted_by_user_id IS NULL) = (accounted_at IS NULL)");
                    table.CheckConstraint("ck_dmd_transfer_request_approved_pair", "(approved_by_user_id IS NULL) = (approved_at IS NULL)");
                    table.CheckConstraint("ck_dmd_transfer_request_approver_not_raiser", "approved_by_user_id IS NULL OR approved_by_user_id <> requested_by_user_id");
                    table.CheckConstraint("ck_dmd_transfer_request_authority_not_blank", "length(trim(authority_reference)) > 0");
                    table.CheckConstraint("ck_dmd_transfer_request_carrier_not_blank", "length(trim(carrier_name)) > 0");
                    table.CheckConstraint("ck_dmd_transfer_request_carrier_pair", "(carrier_recorded_by_user_id IS NULL) = (carrier_signed_at IS NULL)");
                    table.CheckConstraint("ck_dmd_transfer_request_closed_has_account_entry", "status_code <> 'CLOSED' OR (accounted_at IS NOT NULL AND closed_at IS NOT NULL)");
                    table.CheckConstraint("ck_dmd_transfer_request_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_dmd_transfer_request_in_transit_has_carrier", "status_code NOT IN ('IN_TRANSIT','TRANSFERRED') OR carrier_signed_at IS NOT NULL");
                    table.CheckConstraint("ck_dmd_transfer_request_is_temporary", "is_temporary IN (0,1)");
                    table.CheckConstraint("ck_dmd_transfer_request_permanent_has_no_end_date", "is_temporary = 1 OR expected_return_on IS NULL");
                    table.CheckConstraint("ck_dmd_transfer_request_prepared_has_voucher", "status_code NOT IN ('PREPARED','VERIFIED','IN_TRANSIT','TRANSFERRED') OR dispatch_document_id IS NOT NULL");
                    table.CheckConstraint("ck_dmd_transfer_request_prepared_pair", "(prepared_by_user_id IS NULL) = (prepared_at IS NULL)");
                    table.CheckConstraint("ck_dmd_transfer_request_received_pair", "(received_by_user_id IS NULL) = (received_at IS NULL)");
                    table.CheckConstraint("ck_dmd_transfer_request_rejected_or_cancelled_has_reason", "status_code NOT IN ('REJECTED','CANCELLED','LOST_IN_TRANSIT','RETURNED_TO_KOTE') OR status_reason IS NOT NULL");
                    table.CheckConstraint("ck_dmd_transfer_request_status_code", "status_code IN ('RAISED','APPROVED','REJECTED','PREPARED','VERIFIED','IN_TRANSIT','TRANSFERRED','RETURNED_TO_KOTE','LOST_IN_TRANSIT','CLOSED','CANCELLED')");
                    table.CheckConstraint("ck_dmd_transfer_request_stores_differ", "from_store_id <> to_store_id");
                    table.CheckConstraint("ck_dmd_transfer_request_temporary_has_end_date", "is_temporary = 0 OR expected_return_on IS NOT NULL");
                    table.CheckConstraint("ck_dmd_transfer_request_transfer_number_not_blank", "length(trim(transfer_number)) > 0");
                    table.CheckConstraint("ck_dmd_transfer_request_transferred_has_acknowledgement", "status_code <> 'TRANSFERRED' OR (received_at IS NOT NULL AND consignee_name IS NOT NULL AND receipt_document_id IS NOT NULL)");
                    table.CheckConstraint("ck_dmd_transfer_request_verified_pair", "(verified_by_user_id IS NULL) = (verified_at IS NULL)");
                    table.CheckConstraint("ck_dmd_transfer_request_verifier_not_preparer", "verified_by_user_id IS NULL OR prepared_by_user_id IS NULL OR verified_by_user_id <> prepared_by_user_id");
                    table.ForeignKey(
                        name: "fk_dmd_transfer_request_accounted_by_user_id",
                        column: x => x.accounted_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_transfer_request_approved_by_user_id",
                        column: x => x.approved_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_transfer_request_carrier_recorded_by_user_id",
                        column: x => x.carrier_recorded_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_transfer_request_dispatch_document_id",
                        column: x => x.dispatch_document_id,
                        principalTable: "trx_document",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_transfer_request_from_store_id",
                        column: x => x.from_store_id,
                        principalTable: "org_store",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_transfer_request_prepared_by_user_id",
                        column: x => x.prepared_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_transfer_request_receipt_document_id",
                        column: x => x.receipt_document_id,
                        principalTable: "trx_document",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_transfer_request_received_by_user_id",
                        column: x => x.received_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_transfer_request_requested_by_user_id",
                        column: x => x.requested_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_transfer_request_returns_request_id",
                        column: x => x.returns_request_id,
                        principalTable: "dmd_transfer_request",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_transfer_request_to_store_id",
                        column: x => x.to_store_id,
                        principalTable: "org_store",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_transfer_request_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_transfer_request_verified_by_user_id",
                        column: x => x.verified_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "dmd_transfer_line",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    request_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    line_no = table.Column<int>(type: "INTEGER", nullable: false),
                    item_type_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    serialized_item_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    lot_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dmd_transfer_line", x => x.id);
                    table.CheckConstraint("ck_dmd_transfer_line_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_dmd_transfer_line_line_no_positive", "line_no > 0");
                    table.CheckConstraint("ck_dmd_transfer_line_quantity_positive", "quantity > 0");
                    table.CheckConstraint("ck_dmd_transfer_line_serial_has_quantity_one", "serialized_item_id IS NULL OR quantity = 1");
                    table.CheckConstraint("ck_dmd_transfer_line_serial_or_lot", "serialized_item_id IS NULL OR lot_id IS NULL");
                    table.ForeignKey(
                        name: "fk_dmd_transfer_line_item_type_id",
                        column: x => x.item_type_id,
                        principalTable: "inv_item_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_transfer_line_lot_id",
                        column: x => x.lot_id,
                        principalTable: "inv_lot",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_transfer_line_request_id",
                        column: x => x.request_id,
                        principalTable: "dmd_transfer_request",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_transfer_line_serialized_item_id",
                        column: x => x.serialized_item_id,
                        principalTable: "inv_serialized_item",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_dmd_transfer_line_serialized_item_id",
                table: "dmd_transfer_line",
                column: "serialized_item_id");

            migrationBuilder.CreateIndex(
                name: "ux_dmd_transfer_line_request_id_line_no",
                table: "dmd_transfer_line",
                columns: new[] { "request_id", "line_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_dmd_transfer_request_to_store_id_status_code",
                table: "dmd_transfer_request",
                columns: new[] { "to_store_id", "status_code" });

            migrationBuilder.CreateIndex(
                name: "ix_dmd_transfer_request_unit_id_status_code",
                table: "dmd_transfer_request",
                columns: new[] { "unit_id", "status_code" });

            migrationBuilder.CreateIndex(
                name: "ux_dmd_transfer_request_transfer_number",
                table: "dmd_transfer_request",
                column: "transfer_number",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "dmd_transfer_line");

            migrationBuilder.DropTable(
                name: "dmd_transfer_request");
        }
    }
}
