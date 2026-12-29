using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFiringCleaning : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "post_cleaning_id",
                table: "mnt_training_firing",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "pre_cleaning_id",
                table: "mnt_training_firing",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddForeignKey(
                name: "fk_mnt_training_firing_post_cleaning_id",
                table: "mnt_training_firing",
                column: "post_cleaning_id",
                principalTable: "mnt_inspection",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_mnt_training_firing_pre_cleaning_id",
                table: "mnt_training_firing",
                column: "pre_cleaning_id",
                principalTable: "mnt_inspection",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_mnt_training_firing_post_cleaning_id",
                table: "mnt_training_firing");

            migrationBuilder.DropForeignKey(
                name: "fk_mnt_training_firing_pre_cleaning_id",
                table: "mnt_training_firing");

            migrationBuilder.DropColumn(
                name: "post_cleaning_id",
                table: "mnt_training_firing");

            migrationBuilder.DropColumn(
                name: "pre_cleaning_id",
                table: "mnt_training_firing");
        }
    }
}
