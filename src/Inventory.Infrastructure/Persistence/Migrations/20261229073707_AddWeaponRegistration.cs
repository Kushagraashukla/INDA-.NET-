using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWeaponRegistration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "rcp_weapon_registration",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    registration_number = table.Column<string>(type: "TEXT", nullable: false),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    store_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    owner_unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    authority_reference = table.Column<string>(type: "TEXT", nullable: false),
                    voucher_reference = table.Column<string>(type: "TEXT", nullable: true),
                    remarks = table.Column<string>(type: "TEXT", nullable: true),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "PENDING_JCO_VERIFICATION"),
                    revision = table.Column<int>(type: "INTEGER", nullable: false),
                    submission_key = table.Column<string>(type: "TEXT", nullable: true),
                    submitted_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    submitted_by_name = table.Column<string>(type: "TEXT", nullable: false),
                    submitted_by_role = table.Column<string>(type: "TEXT", nullable: true),
                    submitted_at = table.Column<string>(type: "TEXT", nullable: false),
                    decision_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    decision_at = table.Column<string>(type: "TEXT", nullable: true),
                    decision_remarks = table.Column<string>(type: "TEXT", nullable: true),
                    document_generated_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    document_generated_at = table.Column<string>(type: "TEXT", nullable: true),
                    signed_confirmed_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    signed_confirmed_at = table.Column<string>(type: "TEXT", nullable: true),
                    signed_note = table.Column<string>(type: "TEXT", nullable: true),
                    posted_at = table.Column<string>(type: "TEXT", nullable: true),
                    posted_document_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    created_at = table.Column<string>(type: "TEXT", nullable: false),
                    updated_at = table.Column<string>(type: "TEXT", nullable: false),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rcp_weapon_registration", x => x.id);
                    table.CheckConstraint("ck_rcp_weapon_registration_authority_reference", "length(trim(authority_reference)) > 0");
                    table.CheckConstraint("ck_rcp_weapon_registration_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_rcp_weapon_registration_posted", "status_code <> 'POSTED' OR (posted_at IS NOT NULL AND posted_document_id IS NOT NULL AND signed_confirmed_at IS NOT NULL)");
                    table.CheckConstraint("ck_rcp_weapon_registration_status_code", "status_code IN ('PENDING_JCO_VERIFICATION','RETURNED','REJECTED','APPROVED','POSTED')");
                    table.ForeignKey(
                        name: "fk_rcp_weapon_registration_decision_by_user_id",
                        column: x => x.decision_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rcp_weapon_registration_document_generated_by_user_id",
                        column: x => x.document_generated_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rcp_weapon_registration_owner_unit_id",
                        column: x => x.owner_unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rcp_weapon_registration_posted_document_id",
                        column: x => x.posted_document_id,
                        principalTable: "trx_document",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rcp_weapon_registration_signed_confirmed_by_user_id",
                        column: x => x.signed_confirmed_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rcp_weapon_registration_store_id",
                        column: x => x.store_id,
                        principalTable: "org_store",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rcp_weapon_registration_submitted_by_user_id",
                        column: x => x.submitted_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rcp_weapon_registration_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rcp_weapon_registration_event",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    registration_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    event_code = table.Column<string>(type: "TEXT", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    actor_name = table.Column<string>(type: "TEXT", nullable: false),
                    occurred_at = table.Column<string>(type: "TEXT", nullable: false),
                    remarks = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rcp_weapon_registration_event", x => x.id);
                    table.CheckConstraint("ck_rcp_weapon_registration_event_event_code", "event_code IN ('SUBMITTED','RESUBMITTED','RETURNED','REJECTED','APPROVED','DOCUMENT_GENERATED','SIGNED_CONFIRMED','POSTED')");
                    table.CheckConstraint("ck_rcp_weapon_registration_event_id_length", "length(id) = 36");
                    table.ForeignKey(
                        name: "fk_rcp_weapon_registration_event_actor_user_id",
                        column: x => x.actor_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rcp_weapon_registration_event_registration_id",
                        column: x => x.registration_id,
                        principalTable: "rcp_weapon_registration",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rcp_weapon_registration_line",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    registration_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    line_no = table.Column<int>(type: "INTEGER", nullable: false),
                    item_type_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    serial_number = table.Column<string>(type: "TEXT", nullable: false),
                    condition_code = table.Column<string>(type: "TEXT", nullable: false),
                    serialized_item_id = table.Column<Guid>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rcp_weapon_registration_line", x => x.id);
                    table.CheckConstraint("ck_rcp_weapon_registration_line_condition_code", "condition_code IN ('SERVICEABLE','UNSERVICEABLE')");
                    table.CheckConstraint("ck_rcp_weapon_registration_line_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_rcp_weapon_registration_line_serial_number", "length(trim(serial_number)) > 0");
                    table.ForeignKey(
                        name: "fk_rcp_weapon_registration_line_item_type_id",
                        column: x => x.item_type_id,
                        principalTable: "inv_item_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rcp_weapon_registration_line_registration_id",
                        column: x => x.registration_id,
                        principalTable: "rcp_weapon_registration",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rcp_weapon_registration_line_serialized_item_id",
                        column: x => x.serialized_item_id,
                        principalTable: "inv_serialized_item",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_rcp_weapon_registration_unit_status",
                table: "rcp_weapon_registration",
                columns: new[] { "unit_id", "status_code" });

            migrationBuilder.CreateIndex(
                name: "ux_rcp_weapon_registration_number",
                table: "rcp_weapon_registration",
                column: "registration_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_rcp_weapon_registration_submission_key",
                table: "rcp_weapon_registration",
                columns: new[] { "submitted_by_user_id", "submission_key" },
                unique: true,
                filter: "submission_key IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_rcp_weapon_registration_event_registration",
                table: "rcp_weapon_registration_event",
                columns: new[] { "registration_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ix_rcp_weapon_registration_line_serial",
                table: "rcp_weapon_registration_line",
                columns: new[] { "item_type_id", "serial_number" });

            migrationBuilder.CreateIndex(
                name: "ux_rcp_weapon_registration_line_no",
                table: "rcp_weapon_registration_line",
                columns: new[] { "registration_id", "line_no" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "rcp_weapon_registration_event");

            migrationBuilder.DropTable(
                name: "rcp_weapon_registration_line");

            migrationBuilder.DropTable(
                name: "rcp_weapon_registration");
        }
    }
}
