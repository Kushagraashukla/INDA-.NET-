using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KotePrivateArms : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "rec_private_arm",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    arm_number = table.Column<string>(type: "TEXT", nullable: false),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    owner_person_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    description = table.Column<string>(type: "TEXT", nullable: false),
                    serial_number = table.Column<string>(type: "TEXT", nullable: false),
                    licence_reference = table.Column<string>(type: "TEXT", nullable: false),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "AWAITING_APPROVAL"),
                    approval_request_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    registered_at = table.Column<string>(type: "TEXT", nullable: false),
                    registered_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rec_private_arm", x => x.id);
                    table.CheckConstraint("ck_rec_private_arm_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_rec_private_arm_status_code", "status_code IN ('AWAITING_APPROVAL','AUTHORISED','REJECTED')");
                    table.ForeignKey(
                        name: "fk_rec_private_arm_approval_request_id",
                        column: x => x.approval_request_id,
                        principalTable: "apr_request",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_private_arm_owner_person_id",
                        column: x => x.owner_person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_private_arm_registered_by_user_id",
                        column: x => x.registered_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_private_arm_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rec_private_arm_movement",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    private_arm_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    kind_code = table.Column<string>(type: "TEXT", nullable: false),
                    moved_at = table.Column<string>(type: "TEXT", nullable: false),
                    recorded_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    remarks = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rec_private_arm_movement", x => x.id);
                    table.CheckConstraint("ck_rec_private_arm_movement_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_rec_private_arm_movement_kind_code", "kind_code IN ('DEPOSIT','WITHDRAW')");
                    table.ForeignKey(
                        name: "fk_rec_private_arm_movement_private_arm_id",
                        column: x => x.private_arm_id,
                        principalTable: "rec_private_arm",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_private_arm_movement_recorded_by_user_id",
                        column: x => x.recorded_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_rec_private_arm_owner_person_id",
                table: "rec_private_arm",
                column: "owner_person_id");

            migrationBuilder.CreateIndex(
                name: "ux_rec_private_arm_arm_number",
                table: "rec_private_arm",
                column: "arm_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_rec_private_arm_serial_number",
                table: "rec_private_arm",
                column: "serial_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_rec_private_arm_movement_private_arm_id",
                table: "rec_private_arm_movement",
                column: "private_arm_id");

            // Literal copy of the SchemaSql append-only triggers for the new movement table.
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_rec_private_arm_movement_no_update BEFORE UPDATE ON rec_private_arm_movement
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'rec_private_arm_movement: append-only record cannot be changed or deleted');
                END;
                """);
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_rec_private_arm_movement_no_delete BEFORE DELETE ON rec_private_arm_movement
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'rec_private_arm_movement: append-only record cannot be changed or deleted');
                END;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "rec_private_arm_movement");

            migrationBuilder.DropTable(
                name: "rec_private_arm");
        }
    }
}
