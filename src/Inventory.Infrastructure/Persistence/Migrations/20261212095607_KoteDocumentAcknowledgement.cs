using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KoteDocumentAcknowledgement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "trx_document_acknowledgement",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    document_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    acknowledged_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    person_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    acknowledged_at = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trx_document_acknowledgement", x => x.id);
                    table.CheckConstraint("ck_trx_document_acknowledgement_id_length", "length(id) = 36");
                    table.ForeignKey(
                        name: "fk_trx_document_acknowledgement_acknowledged_by_user_id",
                        column: x => x.acknowledged_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_document_acknowledgement_document_id",
                        column: x => x.document_id,
                        principalTable: "trx_document",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_trx_document_acknowledgement_person_id",
                        column: x => x.person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_trx_document_acknowledgement_document_id",
                table: "trx_document_acknowledgement",
                column: "document_id",
                unique: true);

            // Literal copy of the SchemaSql append-only triggers for the new table.
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_trx_document_acknowledgement_no_update BEFORE UPDATE ON trx_document_acknowledgement
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'trx_document_acknowledgement: append-only record cannot be changed or deleted');
                END;
                """);
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_trx_document_acknowledgement_no_delete BEFORE DELETE ON trx_document_acknowledgement
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'trx_document_acknowledgement: append-only record cannot be changed or deleted');
                END;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "trx_document_acknowledgement");
        }
    }
}
