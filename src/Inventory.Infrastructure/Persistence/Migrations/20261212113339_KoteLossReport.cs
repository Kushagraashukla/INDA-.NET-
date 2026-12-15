using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KoteLossReport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "rec_loss_report",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    report_number = table.Column<string>(type: "TEXT", nullable: false),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    item_type_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    serialized_item_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    kind_code = table.Column<string>(type: "TEXT", nullable: false),
                    discovered_at = table.Column<string>(type: "TEXT", nullable: false),
                    circumstances = table.Column<string>(type: "TEXT", nullable: false),
                    reported_at = table.Column<string>(type: "TEXT", nullable: false),
                    reported_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "REPORTED"),
                    inquiry_request_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    inquiry_ordered_at = table.Column<string>(type: "TEXT", nullable: true),
                    findings = table.Column<string>(type: "TEXT", nullable: true),
                    closed_at = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rec_loss_report", x => x.id);
                    table.CheckConstraint("ck_rec_loss_report_closed", "status_code <> 'CLOSED' OR (closed_at IS NOT NULL AND findings IS NOT NULL)");
                    table.CheckConstraint("ck_rec_loss_report_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_rec_loss_report_kind_code", "kind_code IN ('LOSS','DAMAGE')");
                    table.CheckConstraint("ck_rec_loss_report_quantity", "quantity > 0");
                    table.CheckConstraint("ck_rec_loss_report_status_code", "status_code IN ('REPORTED','ORDER_PENDING','INQUIRY_ORDERED','CLOSED')");
                    table.ForeignKey(
                        name: "fk_rec_loss_report_inquiry_request_id",
                        column: x => x.inquiry_request_id,
                        principalTable: "apr_request",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_loss_report_item_type_id",
                        column: x => x.item_type_id,
                        principalTable: "inv_item_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_loss_report_reported_by_user_id",
                        column: x => x.reported_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_loss_report_serialized_item_id",
                        column: x => x.serialized_item_id,
                        principalTable: "inv_serialized_item",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_loss_report_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_rec_loss_report_status_code",
                table: "rec_loss_report",
                column: "status_code");

            migrationBuilder.CreateIndex(
                name: "ix_rec_loss_report_unit_id",
                table: "rec_loss_report",
                column: "unit_id");

            migrationBuilder.CreateIndex(
                name: "ux_rec_loss_report_report_number",
                table: "rec_loss_report",
                column: "report_number",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "rec_loss_report");
        }
    }
}
