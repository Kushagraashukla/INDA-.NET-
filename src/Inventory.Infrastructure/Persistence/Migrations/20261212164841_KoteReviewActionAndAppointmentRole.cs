using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KoteReviewActionAndAppointmentRole : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "rec_appointment_role",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    appointment_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    role_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rec_appointment_role", x => x.id);
                    table.CheckConstraint("ck_rec_appointment_role_id_length", "length(id) = 36");
                    table.ForeignKey(
                        name: "fk_rec_appointment_role_appointment_id",
                        column: x => x.appointment_id,
                        principalTable: "org_appointment",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_appointment_role_role_id",
                        column: x => x.role_id,
                        principalTable: "idn_role",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rec_review_action",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    action_number = table.Column<string>(type: "TEXT", nullable: false),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    review_month = table.Column<string>(type: "TEXT", nullable: false),
                    decision = table.Column<string>(type: "TEXT", nullable: false),
                    owner_person_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    target_date = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "OPEN"),
                    recorded_at = table.Column<string>(type: "TEXT", nullable: false),
                    recorded_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    completed_at = table.Column<string>(type: "TEXT", nullable: true),
                    completion_remarks = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rec_review_action", x => x.id);
                    table.CheckConstraint("ck_rec_review_action_done", "status_code <> 'DONE' OR (completed_at IS NOT NULL AND completion_remarks IS NOT NULL)");
                    table.CheckConstraint("ck_rec_review_action_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_rec_review_action_status_code", "status_code IN ('OPEN','DONE')");
                    table.ForeignKey(
                        name: "fk_rec_review_action_owner_person_id",
                        column: x => x.owner_person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_review_action_recorded_by_user_id",
                        column: x => x.recorded_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_review_action_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_rec_appointment_role_appointment_id_role_id",
                table: "rec_appointment_role",
                columns: new[] { "appointment_id", "role_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_rec_review_action_status_code",
                table: "rec_review_action",
                column: "status_code");

            migrationBuilder.CreateIndex(
                name: "ix_rec_review_action_unit_id",
                table: "rec_review_action",
                column: "unit_id");

            migrationBuilder.CreateIndex(
                name: "ux_rec_review_action_action_number",
                table: "rec_review_action",
                column: "action_number",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "rec_appointment_role");

            migrationBuilder.DropTable(
                name: "rec_review_action");
        }
    }
}
