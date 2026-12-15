using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KoteDocumentLibrary : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "rec_controlled_document",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    document_code = table.Column<string>(type: "TEXT", nullable: false),
                    version_no = table.Column<int>(type: "INTEGER", nullable: false),
                    title = table.Column<string>(type: "TEXT", nullable: false),
                    category_code = table.Column<string>(type: "TEXT", nullable: false),
                    summary = table.Column<string>(type: "TEXT", nullable: false),
                    issued_on = table.Column<string>(type: "TEXT", nullable: false),
                    review_due_on = table.Column<string>(type: "TEXT", nullable: true),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "AWAITING_APPROVAL"),
                    supersedes_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    approval_request_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    proposed_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    proposed_at = table.Column<string>(type: "TEXT", nullable: false),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rec_controlled_document", x => x.id);
                    table.CheckConstraint("ck_rec_controlled_document_category_code", "category_code IN ('SOP','ORDER','ANNEXURE','OTHER')");
                    table.CheckConstraint("ck_rec_controlled_document_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_rec_controlled_document_status_code", "status_code IN ('AWAITING_APPROVAL','CURRENT','SUPERSEDED','REJECTED')");
                    table.CheckConstraint("ck_rec_controlled_document_version_no", "version_no >= 1");
                    table.ForeignKey(
                        name: "fk_rec_controlled_document_approval_request_id",
                        column: x => x.approval_request_id,
                        principalTable: "apr_request",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_controlled_document_proposed_by_user_id",
                        column: x => x.proposed_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_controlled_document_supersedes_id",
                        column: x => x.supersedes_id,
                        principalTable: "rec_controlled_document",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_controlled_document_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_rec_controlled_document_code_awaiting",
                table: "rec_controlled_document",
                column: "document_code",
                unique: true,
                filter: "status_code = 'AWAITING_APPROVAL'");

            migrationBuilder.CreateIndex(
                name: "ux_rec_controlled_document_code_version",
                table: "rec_controlled_document",
                columns: new[] { "document_code", "version_no" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "rec_controlled_document");
        }
    }
}
