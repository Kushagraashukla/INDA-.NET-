using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReturnRequestUnreturned : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_dmd_return_request_cancelled_has_reason",
                table: "dmd_return_request");

            migrationBuilder.DropCheckConstraint(
                name: "ck_dmd_return_request_status_code",
                table: "dmd_return_request");

            migrationBuilder.AddCheckConstraint(
                name: "ck_dmd_return_request_cancelled_has_reason",
                table: "dmd_return_request",
                sql: "status_code NOT IN ('CANCELLED','UNRETURNED') OR cancel_reason IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_dmd_return_request_status_code",
                table: "dmd_return_request",
                sql: "status_code IN ('REQUESTED','PRESENTED','RECEIVED','VERIFIED','ACKNOWLEDGED','ACCOUNTED','CLOSED','CANCELLED','UNRETURNED')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_dmd_return_request_cancelled_has_reason",
                table: "dmd_return_request");

            migrationBuilder.DropCheckConstraint(
                name: "ck_dmd_return_request_status_code",
                table: "dmd_return_request");

            migrationBuilder.AddCheckConstraint(
                name: "ck_dmd_return_request_cancelled_has_reason",
                table: "dmd_return_request",
                sql: "status_code <> 'CANCELLED' OR cancel_reason IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_dmd_return_request_status_code",
                table: "dmd_return_request",
                sql: "status_code IN ('REQUESTED','PRESENTED','RECEIVED','VERIFIED','ACKNOWLEDGED','ACCOUNTED','CLOSED','CANCELLED')");
        }
    }
}
