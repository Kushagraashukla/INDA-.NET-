using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KoteCondemnation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "mnt_condemnation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    condemnation_number = table.Column<string>(type: "TEXT", nullable: false),
                    serialized_item_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    case_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    reason = table.Column<string>(type: "TEXT", nullable: false),
                    proposed_at = table.Column<string>(type: "TEXT", nullable: false),
                    proposed_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "AWAITING_APPROVAL"),
                    approval_request_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    decided_at = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mnt_condemnation", x => x.id);
                    table.CheckConstraint("ck_mnt_condemnation_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_mnt_condemnation_status_code", "status_code IN ('AWAITING_APPROVAL','APPROVED','REJECTED')");
                    table.ForeignKey(
                        name: "fk_mnt_condemnation_approval_request_id",
                        column: x => x.approval_request_id,
                        principalTable: "apr_request",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mnt_condemnation_case_id",
                        column: x => x.case_id,
                        principalTable: "mnt_case",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mnt_condemnation_proposed_by_user_id",
                        column: x => x.proposed_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mnt_condemnation_serialized_item_id",
                        column: x => x.serialized_item_id,
                        principalTable: "inv_serialized_item",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_mnt_condemnation_status_code",
                table: "mnt_condemnation",
                column: "status_code");

            migrationBuilder.CreateIndex(
                name: "ux_mnt_condemnation_condemnation_number",
                table: "mnt_condemnation",
                column: "condemnation_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_mnt_condemnation_serialized_item_id_live",
                table: "mnt_condemnation",
                column: "serialized_item_id",
                unique: true,
                filter: "status_code IN ('AWAITING_APPROVAL','APPROVED')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "mnt_condemnation");
        }
    }
}
