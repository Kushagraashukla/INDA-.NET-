using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PortalsDemandsDispatch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            PortalsDemandsDispatchStatements.DropAll(migrationBuilder);

            migrationBuilder.DropCheckConstraint(
                name: "ck_trx_ledger_entry_presence_code",
                table: "trx_ledger_entry");

            migrationBuilder.DropCheckConstraint(
                name: "ck_trx_document_presence_code",
                table: "trx_document");

            migrationBuilder.DropCheckConstraint(
                name: "ck_inv_holding_presence_code",
                table: "inv_holding");

            migrationBuilder.DropCheckConstraint(
                name: "ck_idn_permission_module_code",
                table: "idn_permission");

            migrationBuilder.DropCheckConstraint(
                name: "ck_aud_security_event_event_type_code",
                table: "aud_security_event");

            migrationBuilder.DropCheckConstraint(
                name: "ck_apr_request_step_decision_code",
                table: "apr_request_step");

            migrationBuilder.DropCheckConstraint(
                name: "ck_apr_request_step_rejection_reason",
                table: "apr_request_step");

            migrationBuilder.AddColumn<string>(
                name: "acknowledged_at",
                table: "trx_document",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "acknowledged_by_user_id",
                table: "trx_document",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "dispatch_document_id",
                table: "trx_document",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "portal_code",
                table: "idn_role",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "step_action_code",
                table: "apr_rule_step",
                type: "TEXT",
                nullable: false,
                defaultValue: "APPROVE");

            migrationBuilder.AddColumn<string>(
                name: "step_action_code",
                table: "apr_request_step",
                type: "TEXT",
                nullable: false,
                defaultValue: "APPROVE");

            migrationBuilder.CreateTable(
                name: "dmd_demand",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    demand_number = table.Column<string>(type: "TEXT", nullable: false),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "DRAFT"),
                    purpose = table.Column<string>(type: "TEXT", nullable: false),
                    required_by = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    created_at = table.Column<string>(type: "TEXT", nullable: false),
                    maker_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    submitted_at = table.Column<string>(type: "TEXT", nullable: true),
                    approval_request_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    remarks = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dmd_demand", x => x.id);
                    table.CheckConstraint("ck_dmd_demand_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_dmd_demand_purpose", "length(trim(purpose)) > 0");
                    table.CheckConstraint("ck_dmd_demand_status_code", "status_code IN ('DRAFT','SUBMITTED','RETURNED','APPROVED','REJECTED','CANCELLED','DISPATCHED','RECEIVED')");
                    table.CheckConstraint("ck_dmd_demand_submitted", "status_code IN ('DRAFT','CANCELLED') OR submitted_at IS NOT NULL");
                    table.ForeignKey(
                        name: "fk_dmd_demand_approval_request_id",
                        column: x => x.approval_request_id,
                        principalTable: "apr_request",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_demand_maker_user_id",
                        column: x => x.maker_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_demand_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "dmd_demand_event",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    demand_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    event_code = table.Column<string>(type: "TEXT", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    occurred_at = table.Column<string>(type: "TEXT", nullable: false),
                    approval_request_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    document_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    remarks = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dmd_demand_event", x => x.id);
                    table.CheckConstraint("ck_dmd_demand_event_document", "event_code NOT IN ('DISPATCHED','RECEIVED') OR document_id IS NOT NULL");
                    table.CheckConstraint("ck_dmd_demand_event_event_code", "event_code IN ('CREATED','SUBMITTED','RETURNED','REJECTED','APPROVED','CANCELLED','DISPATCHED','RECEIVED')");
                    table.CheckConstraint("ck_dmd_demand_event_id_length", "length(id) = 36");
                    table.ForeignKey(
                        name: "fk_dmd_demand_event_actor_user_id",
                        column: x => x.actor_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_demand_event_approval_request_id",
                        column: x => x.approval_request_id,
                        principalTable: "apr_request",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_demand_event_demand_id",
                        column: x => x.demand_id,
                        principalTable: "dmd_demand",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_demand_event_document_id",
                        column: x => x.document_id,
                        principalTable: "trx_document",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "dmd_demand_line",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    demand_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    line_no = table.Column<int>(type: "INTEGER", nullable: false),
                    item_type_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    remarks = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dmd_demand_line", x => x.id);
                    table.CheckConstraint("ck_dmd_demand_line_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_dmd_demand_line_line_no", "line_no > 0");
                    table.CheckConstraint("ck_dmd_demand_line_quantity", "quantity > 0");
                    table.ForeignKey(
                        name: "fk_dmd_demand_line_demand_id",
                        column: x => x.demand_id,
                        principalTable: "dmd_demand",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_demand_line_item_type_id",
                        column: x => x.item_type_id,
                        principalTable: "inv_item_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_trx_ledger_entry_presence_code",
                table: "trx_ledger_entry",
                sql: "presence_code IN ('IN_STORE','OUT_ON_DUTY','AWAY_FOR_MAINTENANCE','IN_TRANSIT')");

            migrationBuilder.CreateIndex(
                name: "ux_trx_document_dispatch_document_id",
                table: "trx_document",
                column: "dispatch_document_id",
                unique: true,
                filter: "dispatch_document_id IS NOT NULL AND status_code <> 'CANCELLED'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_trx_document_acknowledged",
                table: "trx_document",
                sql: "(acknowledged_by_user_id IS NULL) = (acknowledged_at IS NULL) AND (acknowledged_at IS NULL OR dispatch_document_id IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_trx_document_dispatch",
                table: "trx_document",
                sql: "dispatch_document_id IS NULL OR document_kind_code = 'RECEIPT'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_trx_document_dispatch_acknowledged",
                table: "trx_document",
                sql: "dispatch_document_id IS NULL OR status_code NOT IN ('SUBMITTED','APPROVED','POSTED') OR acknowledged_at IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_trx_document_in_transit",
                table: "trx_document",
                sql: "presence_code IS NOT 'IN_TRANSIT' OR document_kind_code = 'TRANSFER'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_trx_document_presence_code",
                table: "trx_document",
                sql: "presence_code IS NULL OR presence_code IN ('IN_STORE','OUT_ON_DUTY','AWAY_FOR_MAINTENANCE','IN_TRANSIT')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_inv_holding_presence_code",
                table: "inv_holding",
                sql: "presence_code IN ('IN_STORE','OUT_ON_DUTY','AWAY_FOR_MAINTENANCE','IN_TRANSIT')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_idn_role_portal_code",
                table: "idn_role",
                sql: "portal_code IS NULL OR portal_code IN ('BRIGADE','BATTALION_COMMAND','QUARTERMASTER','KOTE_OPERATIONS','ARMOURER','COMPANY')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_idn_permission_module_code",
                table: "idn_permission",
                sql: "module_code IN ('ADM','ORG','PER','IDN','INV','TRX','ASG','APR','MNT','REC','AUD','RPT','DMD')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_aud_security_event_event_type_code",
                table: "aud_security_event",
                sql: "event_type_code IN ('LOGIN_SUCCESS','LOGIN_FAILURE','LOCKOUT','LOGOUT','PASSWORD_CHANGED','ROLE_GRANT_CHANGED','APPROVAL_RULE_CHANGED','PERIOD_CLOSED','PERIOD_REOPENED','BACKUP_CREATED','BACKUP_RESTORED','MIGRATION_APPLIED','CLOCK_ROLLBACK_DETECTED','INTEGRITY_CHECK','PROFILE_SWITCHED')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_apr_rule_step_step_action_code",
                table: "apr_rule_step",
                sql: "step_action_code IN ('VERIFY','PREPARE','REVIEW','APPROVE','AUTHORISE')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_apr_request_step_decision_code",
                table: "apr_request_step",
                sql: "decision_code IS NULL OR decision_code IN ('APPROVED','REJECTED','RETURNED')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_apr_request_step_rejection_reason",
                table: "apr_request_step",
                sql: "decision_code NOT IN ('REJECTED','RETURNED') OR remarks IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_apr_request_step_step_action_code",
                table: "apr_request_step",
                sql: "step_action_code IN ('VERIFY','PREPARE','REVIEW','APPROVE','AUTHORISE')");

            migrationBuilder.CreateIndex(
                name: "ix_dmd_demand_approval_request_id",
                table: "dmd_demand",
                column: "approval_request_id");

            migrationBuilder.CreateIndex(
                name: "ix_dmd_demand_unit_id_status_code",
                table: "dmd_demand",
                columns: new[] { "unit_id", "status_code" });

            migrationBuilder.CreateIndex(
                name: "ux_dmd_demand_demand_number",
                table: "dmd_demand",
                column: "demand_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_dmd_demand_event_demand_id_occurred_at",
                table: "dmd_demand_event",
                columns: new[] { "demand_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ix_dmd_demand_event_document_id",
                table: "dmd_demand_event",
                column: "document_id");

            migrationBuilder.CreateIndex(
                name: "ix_dmd_demand_line_item_type_id",
                table: "dmd_demand_line",
                column: "item_type_id");

            migrationBuilder.CreateIndex(
                name: "ux_dmd_demand_line_demand_id_line_no",
                table: "dmd_demand_line",
                columns: new[] { "demand_id", "line_no" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_trx_document_acknowledged_by_user_id",
                table: "trx_document",
                column: "acknowledged_by_user_id",
                principalTable: "idn_user",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_trx_document_dispatch_document_id",
                table: "trx_document",
                column: "dispatch_document_id",
                principalTable: "trx_document",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // EF rebuilds the changed tables at the end of this migration; the triggers and expression
            // indexes are created again by the next migration (PortalsDemandsDispatchSchemaObjects).
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Not reversible: removing these tables and columns would destroy demand, dispatch and
            // acknowledgement records. To go back, restore the backup taken before the upgrade (ADR-16).
            throw new InvalidOperationException(
                "This migration cannot be rolled back; restore the verified backup taken before the upgrade instead.");
        }
    }
}
