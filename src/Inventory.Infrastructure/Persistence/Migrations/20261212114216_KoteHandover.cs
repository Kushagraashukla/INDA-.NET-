using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KoteHandover : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "rec_handover",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    handover_number = table.Column<string>(type: "TEXT", nullable: false),
                    unit_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    appointment_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    outgoing_person_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    incoming_person_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    authority_reference = table.Column<string>(type: "TEXT", nullable: false),
                    status_code = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "INITIATED"),
                    initiated_at = table.Column<string>(type: "TEXT", nullable: false),
                    initiated_by_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    verification_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    decided_at = table.Column<string>(type: "TEXT", nullable: true),
                    decided_by_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    remarks = table.Column<string>(type: "TEXT", nullable: true),
                    row_version = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 1L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rec_handover", x => x.id);
                    table.CheckConstraint("ck_rec_handover_id_length", "length(id) = 36");
                    table.CheckConstraint("ck_rec_handover_persons", "outgoing_person_id <> incoming_person_id");
                    table.CheckConstraint("ck_rec_handover_status_code", "status_code IN ('INITIATED','COUNTED','ACCEPTED','DISPUTED')");
                    table.ForeignKey(
                        name: "fk_rec_handover_appointment_id",
                        column: x => x.appointment_id,
                        principalTable: "org_appointment",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_handover_decided_by_user_id",
                        column: x => x.decided_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_handover_incoming_person_id",
                        column: x => x.incoming_person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_handover_initiated_by_user_id",
                        column: x => x.initiated_by_user_id,
                        principalTable: "idn_user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_handover_outgoing_person_id",
                        column: x => x.outgoing_person_id,
                        principalTable: "per_person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_handover_unit_id",
                        column: x => x.unit_id,
                        principalTable: "org_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rec_handover_verification_id",
                        column: x => x.verification_id,
                        principalTable: "rec_verification",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_rec_handover_appointment_id",
                table: "rec_handover",
                column: "appointment_id");

            migrationBuilder.CreateIndex(
                name: "ix_rec_handover_status_code",
                table: "rec_handover",
                column: "status_code");

            migrationBuilder.CreateIndex(
                name: "ux_rec_handover_handover_number",
                table: "rec_handover",
                column: "handover_number",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "rec_handover");
        }
    }
}
