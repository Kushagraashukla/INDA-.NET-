using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddInspectionTeamWorkflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_ver_occurrence_status_code",
                table: "ver_occurrence");

            migrationBuilder.DropCheckConstraint(
                name: "ck_ver_authority_responsibility_code",
                table: "ver_authority");

            migrationBuilder.AddColumn<Guid>(
                name: "default_initial_authority_user_id",
                table: "ver_schedule",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "default_inspector_user_id",
                table: "ver_schedule",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "default_reviewer_user_id",
                table: "ver_schedule",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "answered_by_user_id",
                table: "ver_response",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "initial_authority_ref",
                table: "ver_occurrence",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "initial_authority_user_id",
                table: "ver_occurrence",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "preliminary_remarks",
                table: "ver_occurrence",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "preliminary_submitted_at",
                table: "ver_occurrence",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "reviewing_authority_user_id",
                table: "ver_occurrence",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_ver_occurrence_status_code",
                table: "ver_occurrence",
                sql: "status_code IN ('AWAITING_ASSIGNMENT','DOCUMENTATION_CHECK','ASSIGNED','IN_PROGRESS','SUBMITTED','RETURNED','UNDER_REVIEW','ACCEPTED','CLOSED','CANCELLED')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_ver_authority_responsibility_code",
                table: "ver_authority",
                sql: "responsibility_code IN ('INSPECTOR','REVIEWER','INITIAL_AUTHORITY','ACTION_OWNER','VERIFIER')");

            migrationBuilder.AddForeignKey(
                name: "fk_ver_occurrence_initial_authority_user_id",
                table: "ver_occurrence",
                column: "initial_authority_user_id",
                principalTable: "idn_user",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_ver_occurrence_reviewing_authority_user_id",
                table: "ver_occurrence",
                column: "reviewing_authority_user_id",
                principalTable: "idn_user",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_ver_response_answered_by_user_id",
                table: "ver_response",
                column: "answered_by_user_id",
                principalTable: "idn_user",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_ver_schedule_default_initial_authority_user_id",
                table: "ver_schedule",
                column: "default_initial_authority_user_id",
                principalTable: "idn_user",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_ver_schedule_default_inspector_user_id",
                table: "ver_schedule",
                column: "default_inspector_user_id",
                principalTable: "idn_user",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_ver_schedule_default_reviewer_user_id",
                table: "ver_schedule",
                column: "default_reviewer_user_id",
                principalTable: "idn_user",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_ver_occurrence_initial_authority_user_id",
                table: "ver_occurrence");

            migrationBuilder.DropForeignKey(
                name: "fk_ver_occurrence_reviewing_authority_user_id",
                table: "ver_occurrence");

            migrationBuilder.DropForeignKey(
                name: "fk_ver_response_answered_by_user_id",
                table: "ver_response");

            migrationBuilder.DropForeignKey(
                name: "fk_ver_schedule_default_initial_authority_user_id",
                table: "ver_schedule");

            migrationBuilder.DropForeignKey(
                name: "fk_ver_schedule_default_inspector_user_id",
                table: "ver_schedule");

            migrationBuilder.DropForeignKey(
                name: "fk_ver_schedule_default_reviewer_user_id",
                table: "ver_schedule");

            migrationBuilder.DropCheckConstraint(
                name: "ck_ver_occurrence_status_code",
                table: "ver_occurrence");

            migrationBuilder.DropCheckConstraint(
                name: "ck_ver_authority_responsibility_code",
                table: "ver_authority");

            migrationBuilder.DropColumn(
                name: "default_initial_authority_user_id",
                table: "ver_schedule");

            migrationBuilder.DropColumn(
                name: "default_inspector_user_id",
                table: "ver_schedule");

            migrationBuilder.DropColumn(
                name: "default_reviewer_user_id",
                table: "ver_schedule");

            migrationBuilder.DropColumn(
                name: "answered_by_user_id",
                table: "ver_response");

            migrationBuilder.DropColumn(
                name: "initial_authority_ref",
                table: "ver_occurrence");

            migrationBuilder.DropColumn(
                name: "initial_authority_user_id",
                table: "ver_occurrence");

            migrationBuilder.DropColumn(
                name: "preliminary_remarks",
                table: "ver_occurrence");

            migrationBuilder.DropColumn(
                name: "preliminary_submitted_at",
                table: "ver_occurrence");

            migrationBuilder.DropColumn(
                name: "reviewing_authority_user_id",
                table: "ver_occurrence");

            migrationBuilder.AddCheckConstraint(
                name: "ck_ver_occurrence_status_code",
                table: "ver_occurrence",
                sql: "status_code IN ('AWAITING_ASSIGNMENT','ASSIGNED','IN_PROGRESS','SUBMITTED','RETURNED','UNDER_REVIEW','ACCEPTED','CLOSED','CANCELLED')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_ver_authority_responsibility_code",
                table: "ver_authority",
                sql: "responsibility_code IN ('INSPECTOR','REVIEWER','ACTION_OWNER','VERIFIER')");
        }
    }
}
