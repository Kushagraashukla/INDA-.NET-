using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KoteInspectionObservation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "inspection_id",
                table: "rec_review_action",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "kind_code",
                table: "rec_review_action",
                type: "TEXT",
                nullable: false,
                defaultValue: "REVIEW");

            migrationBuilder.AddColumn<string>(
                name: "observation",
                table: "rec_review_action",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reviewed_at",
                table: "rec_review_action",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "reviewed_by_user_id",
                table: "rec_review_action",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "risk",
                table: "rec_review_action",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_rec_review_action_kind_code",
                table: "rec_review_action",
                sql: "kind_code IN ('REVIEW','OBSERVATION')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_rec_review_action_observation",
                table: "rec_review_action",
                sql: "kind_code <> 'OBSERVATION' OR (observation IS NOT NULL AND risk IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_rec_review_action_reviewed",
                table: "rec_review_action",
                sql: "(reviewed_at IS NULL) = (reviewed_by_user_id IS NULL)");

            migrationBuilder.AddForeignKey(
                name: "fk_rec_review_action_inspection_id",
                table: "rec_review_action",
                column: "inspection_id",
                principalTable: "mnt_inspection",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_rec_review_action_reviewed_by_user_id",
                table: "rec_review_action",
                column: "reviewed_by_user_id",
                principalTable: "idn_user",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_rec_review_action_inspection_id",
                table: "rec_review_action");

            migrationBuilder.DropForeignKey(
                name: "fk_rec_review_action_reviewed_by_user_id",
                table: "rec_review_action");

            migrationBuilder.DropCheckConstraint(
                name: "ck_rec_review_action_kind_code",
                table: "rec_review_action");

            migrationBuilder.DropCheckConstraint(
                name: "ck_rec_review_action_observation",
                table: "rec_review_action");

            migrationBuilder.DropCheckConstraint(
                name: "ck_rec_review_action_reviewed",
                table: "rec_review_action");

            migrationBuilder.DropColumn(
                name: "inspection_id",
                table: "rec_review_action");

            migrationBuilder.DropColumn(
                name: "kind_code",
                table: "rec_review_action");

            migrationBuilder.DropColumn(
                name: "observation",
                table: "rec_review_action");

            migrationBuilder.DropColumn(
                name: "reviewed_at",
                table: "rec_review_action");

            migrationBuilder.DropColumn(
                name: "reviewed_by_user_id",
                table: "rec_review_action");

            migrationBuilder.DropColumn(
                name: "risk",
                table: "rec_review_action");
        }
    }
}
