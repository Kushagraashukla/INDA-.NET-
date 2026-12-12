using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ExternalStageAndItemImage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "dmd_external_stage",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    demand_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    forwarded_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    forwarded_at = table.Column<string>(type: "TEXT", nullable: false),
                    authorised_at = table.Column<string>(type: "TEXT", nullable: false),
                    is_simulated = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                    reference = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dmd_external_stage", x => x.id);
                    table.CheckConstraint("ck_dmd_external_stage_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_dmd_external_stage_is_simulated", "is_simulated IN (0,1)");
                    table.CheckConstraint("ck_dmd_external_stage_simulated_only", "is_simulated = 1");
                    table.ForeignKey(
                        name: "fk_dmd_external_stage_demand_id",
                        column: x => x.demand_id,
                        principalTable: "dmd_demand",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dmd_external_stage_forwarded_by_user_id",
                        column: x => x.forwarded_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "inv_item_image",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    item_type_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    content_type = table.Column<string>(type: "TEXT", nullable: false),
                    content = table.Column<byte[]>(type: "BLOB", nullable: false),
                    source_note = table.Column<string>(type: "TEXT", nullable: false),
                    uploaded_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    uploaded_at = table.Column<string>(type: "TEXT", nullable: false),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inv_item_image", x => x.id);
                    table.CheckConstraint("ck_inv_item_image_content_size", "length(content) BETWEEN 1 AND 1048576");
                    table.CheckConstraint("ck_inv_item_image_content_type", "content_type IN ('image/png','image/jpeg')");
                    table.CheckConstraint("ck_inv_item_image_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_inv_item_image_source_note", "length(trim(source_note)) > 0");
                    table.ForeignKey(
                        name: "fk_inv_item_image_item_type_id",
                        column: x => x.item_type_id,
                        principalTable: "inv_item_type",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_inv_item_image_uploaded_by_user_id",
                        column: x => x.uploaded_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_dmd_external_stage_demand_id",
                table: "dmd_external_stage",
                column: "demand_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_inv_item_image_item_type_id",
                table: "inv_item_image",
                column: "item_type_id",
                unique: true);

            // Literal copy of the SchemaSql append-only triggers for the new table.
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_dmd_external_stage_no_update BEFORE UPDATE ON dmd_external_stage
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'dmd_external_stage: append-only record cannot be changed or deleted');
                END;
                """);
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_dmd_external_stage_no_delete BEFORE DELETE ON dmd_external_stage
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'dmd_external_stage: append-only record cannot be changed or deleted');
                END;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "dmd_external_stage");

            migrationBuilder.DropTable(
                name: "inv_item_image");
        }
    }
}
