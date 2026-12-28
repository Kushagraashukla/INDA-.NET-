using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDirectDutyIssue : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_dmd_duty_issue_line_verified",
                table: "dmd_duty_issue_line");

            migrationBuilder.AddColumn<bool>(
                name: "is_direct",
                table: "dmd_duty_issue_line",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "is_direct",
                table: "dmd_duty_indent",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddCheckConstraint(
                name: "ck_dmd_duty_issue_line_is_direct",
                table: "dmd_duty_issue_line",
                sql: "is_direct IN (0,1)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_dmd_duty_issue_line_verified",
                table: "dmd_duty_issue_line",
                sql: "status_code IN ('PREPARED','REJECTED','CANCELLED') OR verified_by_user_id IS NOT NULL OR is_direct = 1");

            migrationBuilder.AddCheckConstraint(
                name: "ck_dmd_duty_indent_is_direct",
                table: "dmd_duty_indent",
                sql: "is_direct IN (0,1)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_dmd_duty_issue_line_is_direct",
                table: "dmd_duty_issue_line");

            migrationBuilder.DropCheckConstraint(
                name: "ck_dmd_duty_issue_line_verified",
                table: "dmd_duty_issue_line");

            migrationBuilder.DropCheckConstraint(
                name: "ck_dmd_duty_indent_is_direct",
                table: "dmd_duty_indent");

            migrationBuilder.DropColumn(
                name: "is_direct",
                table: "dmd_duty_issue_line");

            migrationBuilder.DropColumn(
                name: "is_direct",
                table: "dmd_duty_indent");

            migrationBuilder.AddCheckConstraint(
                name: "ck_dmd_duty_issue_line_verified",
                table: "dmd_duty_issue_line",
                sql: "status_code IN ('PREPARED','REJECTED','CANCELLED') OR verified_by_user_id IS NOT NULL");
        }
    }
}
