using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KoteDocumentClosure : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "purpose",
                table: "trx_document",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "trx_document_closure",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    document_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    reconciled_at = table.Column<string>(type: "TEXT", nullable: false),
                    reconciled_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    closed_at = table.Column<string>(type: "TEXT", nullable: true),
                    closed_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    remarks = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trx_document_closure", x => x.id);
                    table.CheckConstraint("ck_trx_document_closure_closed", "(closed_at IS NULL) = (closed_by_user_id IS NULL)");
                    table.CheckConstraint("ck_trx_document_closure_id_length", "length(id) = 36");
                    table.ForeignKey(
                        name: "fk_trx_document_closure_closed_by_user_id",
                        column: x => x.closed_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_document_closure_document_id",
                        column: x => x.document_id,
                        principalTable: "trx_document",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_document_closure_reconciled_by_user_id",
                        column: x => x.reconciled_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_trx_document_closure_document_id",
                table: "trx_document_closure",
                column: "document_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "trx_document_closure");

            migrationBuilder.DropColumn(
                name: "purpose",
                table: "trx_document");
        }
    }
}
