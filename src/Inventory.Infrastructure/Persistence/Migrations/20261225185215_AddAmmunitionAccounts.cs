using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAmmunitionAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "amm_account",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    account_number = table.Column<string>(type: "TEXT", nullable: false),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    item_type_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    lot_reference = table.Column<string>(type: "TEXT", nullable: false),
                    is_active = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                    created_at = table.Column<string>(type: "TEXT", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_amm_account", x => x.id);
                    table.CheckConstraint("ck_amm_account_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_amm_account_is_active", "is_active IN (0,1)");
                    table.ForeignKey(
                        name: "fk_amm_account_created_by_user_id",
                        column: x => x.created_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_amm_account_item_type_id",
                        column: x => x.item_type_id,
                        principalTable: "inv_item_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_amm_account_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "amm_document_ref",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    owner_kind = table.Column<string>(type: "TEXT", nullable: false),
                    owner_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    title = table.Column<string>(type: "TEXT", nullable: false),
                    reference = table.Column<string>(type: "TEXT", nullable: false),
                    added_at = table.Column<string>(type: "TEXT", nullable: false),
                    added_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_amm_document_ref", x => x.id);
                    table.CheckConstraint("ck_amm_document_ref_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_amm_document_ref_owner_kind", "owner_kind IN ('REQUIREMENT','ISSUE','ACKNOWLEDGEMENT','POST_ACTIVITY','RECEIPT','TRANSFER','RECONCILIATION')");
                    table.ForeignKey(
                        name: "fk_amm_document_ref_added_by_user_id",
                        column: x => x.added_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "amm_event",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    requirement_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    account_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    reconciliation_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    action_code = table.Column<string>(type: "TEXT", nullable: false),
                    from_status = table.Column<string>(type: "TEXT", nullable: true),
                    to_status = table.Column<string>(type: "TEXT", nullable: true),
                    actor_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    detail = table.Column<string>(type: "TEXT", nullable: true),
                    at = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_amm_event", x => x.id);
                    table.CheckConstraint("ck_amm_event_id_length", "length(id) = 36");
                    table.ForeignKey(
                        name: "fk_amm_event_actor_user_id",
                        column: x => x.actor_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "amm_reconciliation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    reconciliation_number = table.Column<string>(type: "TEXT", nullable: false),
                    account_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    period_from = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    period_to = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "DECLARED"),
                    custodian_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    declared_balance = table.Column<int>(type: "INTEGER", nullable: false),
                    declared_remarks = table.Column<string>(type: "TEXT", nullable: true),
                    declared_at = table.Column<string>(type: "TEXT", nullable: false),
                    quartermaster_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    book_balance = table.Column<int>(type: "INTEGER", nullable: true),
                    unaccounted_rounds = table.Column<int>(type: "INTEGER", nullable: true),
                    balance_difference = table.Column<int>(type: "INTEGER", nullable: true),
                    comparison_remarks = table.Column<string>(type: "TEXT", nullable: true),
                    compared_at = table.Column<string>(type: "TEXT", nullable: true),
                    discrepancy_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    completed_at = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_amm_reconciliation", x => x.id);
                    table.CheckConstraint("ck_amm_reconciliation_completed_is_matched", "status_code <> 'COMPLETED' OR (discrepancy_id IS NULL AND balance_difference = 0 AND unaccounted_rounds = 0)");
                    table.CheckConstraint("ck_amm_reconciliation_declared_balance", "declared_balance >= 0");
                    table.CheckConstraint("ck_amm_reconciliation_escalated_has_discrepancy", "(status_code = 'ESCALATED') = (discrepancy_id IS NOT NULL)");
                    table.CheckConstraint("ck_amm_reconciliation_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_amm_reconciliation_period", "period_to >= period_from");
                    table.CheckConstraint("ck_amm_reconciliation_status_code", "status_code IN ('DECLARED','MATCHED','ESCALATED','COMPLETED')");
                    table.ForeignKey(
                        name: "fk_amm_reconciliation_account_id",
                        column: x => x.account_id,
                        principalTable: "amm_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_amm_reconciliation_custodian_user_id",
                        column: x => x.custodian_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_amm_reconciliation_discrepancy_id",
                        column: x => x.discrepancy_id,
                        principalTable: "rec_discrepancy",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_amm_reconciliation_quartermaster_user_id",
                        column: x => x.quartermaster_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_amm_reconciliation_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "amm_independent_check",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    reconciliation_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    checked_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    checked_at = table.Column<string>(type: "TEXT", nullable: false),
                    checked_balance = table.Column<int>(type: "INTEGER", nullable: false),
                    remarks = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_amm_independent_check", x => x.id);
                    table.CheckConstraint("ck_amm_independent_check_id_length", "length(id) = 36");
                    table.ForeignKey(
                        name: "fk_amm_independent_check_checked_by_user_id",
                        column: x => x.checked_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_amm_independent_check_reconciliation_id",
                        column: x => x.reconciliation_id,
                        principalTable: "amm_reconciliation",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "amm_requirement",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    requirement_number = table.Column<string>(type: "TEXT", nullable: false),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    item_type_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    purpose = table.Column<string>(type: "TEXT", nullable: false),
                    activity_date = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    authority_reference = table.Column<string>(type: "TEXT", nullable: false),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "SUBMITTED"),
                    submitted_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    submitted_at = table.Column<string>(type: "TEXT", nullable: false),
                    submission_count = table.Column<int>(type: "INTEGER", nullable: false),
                    receiving_authority_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    decision_remarks = table.Column<string>(type: "TEXT", nullable: true),
                    account_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    reconciliation_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    completed_at = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_amm_requirement", x => x.id);
                    table.CheckConstraint("ck_amm_requirement_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_amm_requirement_quantity", "quantity > 0");
                    table.CheckConstraint("ck_amm_requirement_status_code", "status_code IN ('SUBMITTED','RETURNED','APPROVED','ISSUED','ACKNOWLEDGED','ACCOUNTED','RECONCILED','CANCELLED')");
                    table.ForeignKey(
                        name: "fk_amm_requirement_account_id",
                        column: x => x.account_id,
                        principalTable: "amm_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_amm_requirement_item_type_id",
                        column: x => x.item_type_id,
                        principalTable: "inv_item_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_amm_requirement_receiving_authority_user_id",
                        column: x => x.receiving_authority_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_amm_requirement_reconciliation_id",
                        column: x => x.reconciliation_id,
                        principalTable: "amm_reconciliation",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_amm_requirement_submitted_by_user_id",
                        column: x => x.submitted_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_amm_requirement_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "amm_approval",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    requirement_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    decision_code = table.Column<string>(type: "TEXT", nullable: false),
                    decided_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    decided_at = table.Column<string>(type: "TEXT", nullable: false),
                    remarks = table.Column<string>(type: "TEXT", nullable: true),
                    authority_reference = table.Column<string>(type: "TEXT", nullable: false),
                    submission_no = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_amm_approval", x => x.id);
                    table.CheckConstraint("ck_amm_approval_decision_code", "decision_code IN ('APPROVED','RETURNED')");
                    table.CheckConstraint("ck_amm_approval_id_length", "length(id) = 36");
                    table.ForeignKey(
                        name: "fk_amm_approval_decided_by_user_id",
                        column: x => x.decided_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_amm_approval_requirement_id",
                        column: x => x.requirement_id,
                        principalTable: "amm_requirement",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "amm_entry",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    entry_number = table.Column<string>(type: "TEXT", nullable: false),
                    account_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    kind_code = table.Column<string>(type: "TEXT", nullable: false),
                    quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    requirement_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    issue_entry_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    transfer_reference = table.Column<string>(type: "TEXT", nullable: true),
                    authority_reference = table.Column<string>(type: "TEXT", nullable: false),
                    remarks = table.Column<string>(type: "TEXT", nullable: true),
                    recorded_at = table.Column<string>(type: "TEXT", nullable: false),
                    recorded_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_amm_entry", x => x.id);
                    table.CheckConstraint("ck_amm_entry_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_amm_entry_kind_code", "kind_code IN ('RECEIPT','ISSUE','EXPENDITURE','RETURN','TRANSFER_OUT','TRANSFER_IN')");
                    table.CheckConstraint("ck_amm_entry_quantity", "quantity > 0");
                    table.CheckConstraint("ck_amm_entry_requirement_link", "(kind_code IN ('ISSUE','EXPENDITURE','RETURN')) = (requirement_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_amm_entry_account_id",
                        column: x => x.account_id,
                        principalTable: "amm_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_amm_entry_issue_entry_id",
                        column: x => x.issue_entry_id,
                        principalTable: "amm_entry",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_amm_entry_recorded_by_user_id",
                        column: x => x.recorded_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_amm_entry_requirement_id",
                        column: x => x.requirement_id,
                        principalTable: "amm_requirement",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "amm_acknowledgement",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    requirement_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    issue_entry_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    acknowledged_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    acknowledged_at = table.Column<string>(type: "TEXT", nullable: false),
                    quantity_received = table.Column<int>(type: "INTEGER", nullable: false),
                    remarks = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_amm_acknowledgement", x => x.id);
                    table.CheckConstraint("ck_amm_acknowledgement_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_amm_acknowledgement_quantity_received", "quantity_received >= 0");
                    table.ForeignKey(
                        name: "fk_amm_acknowledgement_acknowledged_by_user_id",
                        column: x => x.acknowledged_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_amm_acknowledgement_issue_entry_id",
                        column: x => x.issue_entry_id,
                        principalTable: "amm_entry",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_amm_acknowledgement_requirement_id",
                        column: x => x.requirement_id,
                        principalTable: "amm_requirement",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_amm_account_account_number",
                table: "amm_account",
                column: "account_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_amm_account_unit_item_lot",
                table: "amm_account",
                columns: new[] { "unit_id", "item_type_id", "lot_reference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_amm_acknowledgement_issue_entry_id",
                table: "amm_acknowledgement",
                column: "issue_entry_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_amm_approval_requirement_id_decided_at",
                table: "amm_approval",
                columns: new[] { "requirement_id", "decided_at" });

            migrationBuilder.CreateIndex(
                name: "ix_amm_document_ref_owner",
                table: "amm_document_ref",
                columns: new[] { "owner_kind", "owner_id" });

            migrationBuilder.CreateIndex(
                name: "ix_amm_entry_account_id_recorded_at",
                table: "amm_entry",
                columns: new[] { "account_id", "recorded_at" });

            migrationBuilder.CreateIndex(
                name: "ux_amm_entry_entry_number",
                table: "amm_entry",
                column: "entry_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_amm_entry_requirement_id_kind_code",
                table: "amm_entry",
                columns: new[] { "requirement_id", "kind_code" },
                unique: true,
                filter: "requirement_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_amm_event_account_id_at",
                table: "amm_event",
                columns: new[] { "account_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_amm_event_reconciliation_id_at",
                table: "amm_event",
                columns: new[] { "reconciliation_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_amm_event_requirement_id_at",
                table: "amm_event",
                columns: new[] { "requirement_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ux_amm_independent_check_reconciliation_id",
                table: "amm_independent_check",
                column: "reconciliation_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_amm_reconciliation_unit_id_status_code",
                table: "amm_reconciliation",
                columns: new[] { "unit_id", "status_code" });

            migrationBuilder.CreateIndex(
                name: "ux_amm_reconciliation_account_id_open",
                table: "amm_reconciliation",
                column: "account_id",
                unique: true,
                filter: "status_code IN ('DECLARED','MATCHED')");

            migrationBuilder.CreateIndex(
                name: "ux_amm_reconciliation_discrepancy_id",
                table: "amm_reconciliation",
                column: "discrepancy_id",
                unique: true,
                filter: "discrepancy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_amm_reconciliation_reconciliation_number",
                table: "amm_reconciliation",
                column: "reconciliation_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_amm_requirement_account_id",
                table: "amm_requirement",
                column: "account_id");

            migrationBuilder.CreateIndex(
                name: "ix_amm_requirement_unit_id_status_code",
                table: "amm_requirement",
                columns: new[] { "unit_id", "status_code" });

            migrationBuilder.CreateIndex(
                name: "ux_amm_requirement_requirement_number",
                table: "amm_requirement",
                column: "requirement_number",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "amm_acknowledgement");

            migrationBuilder.DropTable(
                name: "amm_approval");

            migrationBuilder.DropTable(
                name: "amm_document_ref");

            migrationBuilder.DropTable(
                name: "amm_event");

            migrationBuilder.DropTable(
                name: "amm_independent_check");

            migrationBuilder.DropTable(
                name: "amm_entry");

            migrationBuilder.DropTable(
                name: "amm_requirement");

            migrationBuilder.DropTable(
                name: "amm_reconciliation");

            migrationBuilder.DropTable(
                name: "amm_account");
        }
    }
}
