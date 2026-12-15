using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KoteBoard : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "rec_board",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    board_number = table.Column<string>(type: "TEXT", nullable: false),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    kind_code = table.Column<string>(type: "TEXT", nullable: false),
                    purpose = table.Column<string>(type: "TEXT", nullable: false),
                    order_reference = table.Column<string>(type: "TEXT", nullable: false),
                    ordered_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ordered_at = table.Column<string>(type: "TEXT", nullable: false),
                    subject_type = table.Column<string>(type: "TEXT", nullable: true),
                    subject_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "OPEN"),
                    findings = table.Column<string>(type: "TEXT", nullable: true),
                    closed_at = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rec_board", x => x.id);
                    table.CheckConstraint("ck_rec_board_closed", "status_code <> 'CLOSED' OR (closed_at IS NOT NULL AND findings IS NOT NULL)");
                    table.CheckConstraint("ck_rec_board_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_rec_board_kind_code", "kind_code IN ('INQUIRY','SURVEY','VERIFICATION')");
                    table.CheckConstraint("ck_rec_board_order_reference", "length(trim(order_reference)) > 0");
                    table.CheckConstraint("ck_rec_board_status_code", "status_code IN ('OPEN','CLOSED')");
                    table.ForeignKey(
                        name: "fk_rec_board_ordered_by_user_id",
                        column: x => x.ordered_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_board_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_rec_board_status_code",
                table: "rec_board",
                column: "status_code");

            migrationBuilder.CreateIndex(
                name: "ix_rec_board_unit_id",
                table: "rec_board",
                column: "unit_id");

            migrationBuilder.CreateIndex(
                name: "ux_rec_board_board_number",
                table: "rec_board",
                column: "board_number",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "rec_board");
        }
    }
}
