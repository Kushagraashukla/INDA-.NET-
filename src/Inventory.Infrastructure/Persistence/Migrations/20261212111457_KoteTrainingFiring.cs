using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KoteTrainingFiring : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "mnt_training_firing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    firing_number = table.Column<string>(type: "TEXT", nullable: false),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    training_date = table.Column<string>(type: "TEXT", nullable: false),
                    purpose = table.Column<string>(type: "TEXT", nullable: false),
                    authority_reference = table.Column<string>(type: "TEXT", nullable: false),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "PLANNED"),
                    pre_inspection_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    issue_document_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    return_document_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    post_inspection_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    issued_quantity = table.Column<int>(type: "INTEGER", nullable: true),
                    expended_quantity = table.Column<int>(type: "INTEGER", nullable: true),
                    returned_quantity = table.Column<int>(type: "INTEGER", nullable: true),
                    created_at = table.Column<string>(type: "TEXT", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    closed_at = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mnt_training_firing", x => x.id);
                    table.CheckConstraint("ck_mnt_training_firing_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_mnt_training_firing_quantities", "(issued_quantity IS NULL OR issued_quantity >= 0) AND (expended_quantity IS NULL OR expended_quantity >= 0) AND (returned_quantity IS NULL OR returned_quantity >= 0)");
                    table.CheckConstraint("ck_mnt_training_firing_status_code", "status_code IN ('PLANNED','PRE_INSPECTED','ISSUED','CLOSED','MISMATCH')");
                    table.ForeignKey(
                        name: "fk_mnt_training_firing_created_by_user_id",
                        column: x => x.created_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mnt_training_firing_issue_document_id",
                        column: x => x.issue_document_id,
                        principalTable: "trx_document",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mnt_training_firing_post_inspection_id",
                        column: x => x.post_inspection_id,
                        principalTable: "mnt_inspection",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mnt_training_firing_pre_inspection_id",
                        column: x => x.pre_inspection_id,
                        principalTable: "mnt_inspection",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mnt_training_firing_return_document_id",
                        column: x => x.return_document_id,
                        principalTable: "trx_document",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_mnt_training_firing_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_mnt_training_firing_status_code",
                table: "mnt_training_firing",
                column: "status_code");

            migrationBuilder.CreateIndex(
                name: "ix_mnt_training_firing_unit_id",
                table: "mnt_training_firing",
                column: "unit_id");

            migrationBuilder.CreateIndex(
                name: "ux_mnt_training_firing_firing_number",
                table: "mnt_training_firing",
                column: "firing_number",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "mnt_training_firing");
        }
    }
}
