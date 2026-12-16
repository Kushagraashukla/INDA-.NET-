using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PermanentIssueWorkflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "dmd_delegation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    absent_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    delegate_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    scope_unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    from_date = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    to_date = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    remarks = table.Column<string>(type: "TEXT", nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    created_at = table.Column<string>(type: "TEXT", nullable: false),
                    cancelled_at = table.Column<string>(type: "TEXT", nullable: true),
                    cancelled_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dmd_delegation", x => x.id);
                    table.CheckConstraint("ck_dmd_delegation_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_dmd_delegation_not_self", "delegate_user_id IS NULL OR delegate_user_id <> absent_user_id");
                    table.CheckConstraint("ck_dmd_delegation_period", "to_date >= from_date");
                    table.ForeignKey(
                        name: "fk_dmd_delegation_absent_user_id",
                        column: x => x.absent_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_delegation_cancelled_by_user_id",
                        column: x => x.cancelled_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_delegation_created_by_user_id",
                        column: x => x.created_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_delegation_delegate_user_id",
                        column: x => x.delegate_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_delegation_scope_unit_id",
                        column: x => x.scope_unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "dmd_issue_event",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    demand_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    event_code = table.Column<string>(type: "TEXT", nullable: false),
                    stage_code = table.Column<string>(type: "TEXT", nullable: true),
                    actor_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    occurred_at = table.Column<string>(type: "TEXT", nullable: false),
                    remarks = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dmd_issue_event", x => x.id);
                    table.CheckConstraint("ck_dmd_issue_event_id_length", "length(id) = 36");
                    table.ForeignKey(
                        name: "fk_dmd_issue_event_actor_user_id",
                        column: x => x.actor_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_issue_event_demand_id",
                        column: x => x.demand_id,
                        principalTable: "dmd_demand",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "dmd_issue_order",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    order_number = table.Column<string>(type: "TEXT", nullable: true),
                    demand_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "DRAFT"),
                    prepared_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    prepared_at = table.Column<string>(type: "TEXT", nullable: false),
                    approved_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    approved_at = table.Column<string>(type: "TEXT", nullable: true),
                    valid_until = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dmd_issue_order", x => x.id);
                    table.CheckConstraint("ck_dmd_issue_order_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_dmd_issue_order_numbered", "status_code IN ('DRAFT','CANCELLED') OR order_number IS NOT NULL");
                    table.CheckConstraint("ck_dmd_issue_order_status_code", "status_code IN ('DRAFT','ACTIVE','FULFILLED','EXPIRED','CANCELLED')");
                    table.ForeignKey(
                        name: "fk_dmd_issue_order_approved_by_user_id",
                        column: x => x.approved_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_issue_order_demand_id",
                        column: x => x.demand_id,
                        principalTable: "dmd_demand",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_issue_order_prepared_by_user_id",
                        column: x => x.prepared_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "dmd_issue_reservation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    demand_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    serialized_item_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    reserved_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    reserved_at = table.Column<string>(type: "TEXT", nullable: false),
                    state_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "ACTIVE"),
                    released_at = table.Column<string>(type: "TEXT", nullable: true),
                    released_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    release_reason = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dmd_issue_reservation", x => x.id);
                    table.CheckConstraint("ck_dmd_issue_reservation_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_dmd_issue_reservation_released", "state_code = 'ACTIVE' OR released_at IS NOT NULL");
                    table.CheckConstraint("ck_dmd_issue_reservation_state_code", "state_code IN ('ACTIVE','CONSUMED','RELEASED')");
                    table.ForeignKey(
                        name: "fk_dmd_issue_reservation_demand_id",
                        column: x => x.demand_id,
                        principalTable: "dmd_demand",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_issue_reservation_released_by_user_id",
                        column: x => x.released_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_issue_reservation_reserved_by_user_id",
                        column: x => x.reserved_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_issue_reservation_serialized_item_id",
                        column: x => x.serialized_item_id,
                        principalTable: "inv_serialized_item",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "dmd_permanent_issue",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    demand_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    person_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    item_type_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    entitlement_basis = table.Column<string>(type: "TEXT", nullable: false),
                    stage_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "DRAFT"),
                    identical_item_held = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false),
                    is_urgent = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false),
                    urgent_marked_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    urgent_marked_at = table.Column<string>(type: "TEXT", nullable: true),
                    urgent_due_at = table.Column<string>(type: "TEXT", nullable: true),
                    created_at = table.Column<string>(type: "TEXT", nullable: false),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dmd_permanent_issue", x => x.id);
                    table.CheckConstraint("ck_dmd_permanent_issue_entitlement_basis", "length(trim(entitlement_basis)) > 0");
                    table.CheckConstraint("ck_dmd_permanent_issue_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_dmd_permanent_issue_identical_item_held", "identical_item_held IN (0,1)");
                    table.CheckConstraint("ck_dmd_permanent_issue_is_urgent", "is_urgent IN (0,1)");
                    table.CheckConstraint("ck_dmd_permanent_issue_stage_code", "stage_code IN ('DRAFT','RAISED','VERIFIED-COY','COY-APPROVED','RESERVED','QM-CLEARED','SM-VERIFIED','2IC-REVIEWED','CO-APPROVED','ISV-DRAFT','ARMOURER-CONFIRMED','VERIFIED','ACKNOWLEDGED','ISSUED','PENDING-RETURN','CLOSED','RETURNED-TO-HAV','CANCELLED','EXPIRED')");
                    table.CheckConstraint("ck_dmd_permanent_issue_urgent_marker", "is_urgent = 0 OR urgent_marked_by_user_id IS NOT NULL");
                    table.ForeignKey(
                        name: "fk_dmd_permanent_issue_demand_id",
                        column: x => x.demand_id,
                        principalTable: "dmd_demand",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_permanent_issue_item_type_id",
                        column: x => x.item_type_id,
                        principalTable: "inv_item_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_permanent_issue_person_id",
                        column: x => x.person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_permanent_issue_urgent_marked_by_user_id",
                        column: x => x.urgent_marked_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "dmd_issue_handover",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    demand_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    order_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    voucher_number = table.Column<string>(type: "TEXT", nullable: false),
                    document_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    assignment_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    serialized_item_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "ISV-DRAFT"),
                    prepared_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    prepared_at = table.Column<string>(type: "TEXT", nullable: false),
                    armourer_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    armourer_at = table.Column<string>(type: "TEXT", nullable: true),
                    armourer_remarks = table.Column<string>(type: "TEXT", nullable: true),
                    verified_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    verified_at = table.Column<string>(type: "TEXT", nullable: true),
                    verified_remarks = table.Column<string>(type: "TEXT", nullable: true),
                    acknowledged_person_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    acknowledgement_recorded_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    acknowledged_at = table.Column<string>(type: "TEXT", nullable: true),
                    witness_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    witnessed_at = table.Column<string>(type: "TEXT", nullable: true),
                    witness_remarks = table.Column<string>(type: "TEXT", nullable: true),
                    issued_at = table.Column<string>(type: "TEXT", nullable: true),
                    accounted_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    accounted_at = table.Column<string>(type: "TEXT", nullable: true),
                    account_reference = table.Column<string>(type: "TEXT", nullable: true),
                    cancel_reason = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dmd_issue_handover", x => x.id);
                    table.CheckConstraint("ck_dmd_issue_handover_cancelled", "status_code <> 'CANCELLED' OR cancel_reason IS NOT NULL");
                    table.CheckConstraint("ck_dmd_issue_handover_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_dmd_issue_handover_status_code", "status_code IN ('ISV-DRAFT','ARMOURER-CONFIRMED','VERIFIED','ACKNOWLEDGED','ISSUED','ACCOUNTED','CANCELLED')");
                    table.ForeignKey(
                        name: "fk_dmd_issue_handover_accounted_by_user_id",
                        column: x => x.accounted_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_issue_handover_acknowledged_person_id",
                        column: x => x.acknowledged_person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_issue_handover_acknowledgement_recorded_by_user_id",
                        column: x => x.acknowledgement_recorded_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_issue_handover_armourer_user_id",
                        column: x => x.armourer_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_issue_handover_assignment_id",
                        column: x => x.assignment_id,
                        principalTable: "asg_assignment",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_issue_handover_demand_id",
                        column: x => x.demand_id,
                        principalTable: "dmd_demand",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_issue_handover_document_id",
                        column: x => x.document_id,
                        principalTable: "trx_document",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_issue_handover_order_id",
                        column: x => x.order_id,
                        principalTable: "dmd_issue_order",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_issue_handover_prepared_by_user_id",
                        column: x => x.prepared_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_issue_handover_serialized_item_id",
                        column: x => x.serialized_item_id,
                        principalTable: "inv_serialized_item",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_issue_handover_verified_by_user_id",
                        column: x => x.verified_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_issue_handover_witness_user_id",
                        column: x => x.witness_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_dmd_delegation_absent_user_id_from_date",
                table: "dmd_delegation",
                columns: new[] { "absent_user_id", "from_date" });

            migrationBuilder.CreateIndex(
                name: "ix_dmd_delegation_delegate_user_id",
                table: "dmd_delegation",
                column: "delegate_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_dmd_issue_event_demand_id_occurred_at",
                table: "dmd_issue_event",
                columns: new[] { "demand_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ix_dmd_issue_handover_demand_id_status_code",
                table: "dmd_issue_handover",
                columns: new[] { "demand_id", "status_code" });

            migrationBuilder.CreateIndex(
                name: "ux_dmd_issue_handover_document_id",
                table: "dmd_issue_handover",
                column: "document_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_dmd_issue_handover_live_order",
                table: "dmd_issue_handover",
                column: "order_id",
                unique: true,
                filter: "status_code <> 'CANCELLED'");

            migrationBuilder.CreateIndex(
                name: "ux_dmd_issue_handover_voucher_number",
                table: "dmd_issue_handover",
                column: "voucher_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_dmd_issue_order_demand_id_status_code",
                table: "dmd_issue_order",
                columns: new[] { "demand_id", "status_code" });

            migrationBuilder.CreateIndex(
                name: "ux_dmd_issue_order_order_number",
                table: "dmd_issue_order",
                column: "order_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_dmd_issue_reservation_demand_id",
                table: "dmd_issue_reservation",
                column: "demand_id",
                unique: true,
                filter: "state_code = 'ACTIVE'");

            migrationBuilder.CreateIndex(
                name: "ux_dmd_issue_reservation_active_serial",
                table: "dmd_issue_reservation",
                column: "serialized_item_id",
                unique: true,
                filter: "state_code = 'ACTIVE'");

            migrationBuilder.CreateIndex(
                name: "ix_dmd_permanent_issue_person_id_stage_code",
                table: "dmd_permanent_issue",
                columns: new[] { "person_id", "stage_code" });

            migrationBuilder.CreateIndex(
                name: "ix_dmd_permanent_issue_stage_code",
                table: "dmd_permanent_issue",
                column: "stage_code");

            migrationBuilder.CreateIndex(
                name: "ux_dmd_permanent_issue_demand_id",
                table: "dmd_permanent_issue",
                column: "demand_id",
                unique: true);

            // Literal copy of the SchemaSql triggers for the new tables.
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_dmd_permanent_issue_no_delete BEFORE DELETE ON dmd_permanent_issue
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'dmd_permanent_issue: record cannot be deleted; deactivate or cancel it instead');
                END;
                """);
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_dmd_issue_reservation_no_delete BEFORE DELETE ON dmd_issue_reservation
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'dmd_issue_reservation: record cannot be deleted; deactivate or cancel it instead');
                END;
                """);
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_dmd_issue_order_no_delete BEFORE DELETE ON dmd_issue_order
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'dmd_issue_order: record cannot be deleted; deactivate or cancel it instead');
                END;
                """);
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_dmd_issue_handover_no_delete BEFORE DELETE ON dmd_issue_handover
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'dmd_issue_handover: record cannot be deleted; deactivate or cancel it instead');
                END;
                """);
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_dmd_delegation_no_delete BEFORE DELETE ON dmd_delegation
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'dmd_delegation: record cannot be deleted; deactivate or cancel it instead');
                END;
                """);
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_dmd_issue_event_no_update BEFORE UPDATE ON dmd_issue_event
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'dmd_issue_event: append-only record cannot be changed or deleted');
                END;
                """);
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_dmd_issue_event_no_delete BEFORE DELETE ON dmd_issue_event
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'dmd_issue_event: append-only record cannot be changed or deleted');
                END;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "dmd_delegation");

            migrationBuilder.DropTable(
                name: "dmd_issue_event");

            migrationBuilder.DropTable(
                name: "dmd_issue_handover");

            migrationBuilder.DropTable(
                name: "dmd_issue_reservation");

            migrationBuilder.DropTable(
                name: "dmd_permanent_issue");

            migrationBuilder.DropTable(
                name: "dmd_issue_order");
        }
    }
}
