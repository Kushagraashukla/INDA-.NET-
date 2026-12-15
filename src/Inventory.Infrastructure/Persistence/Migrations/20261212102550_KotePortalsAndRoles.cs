using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    /// <summary>Adds the Kote SOP portal codes to the role check.</summary>
    public partial class KotePortalsAndRoles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_idn_role_portal_code",
                table: "idn_role");

            migrationBuilder.AddCheckConstraint(
                name: "ck_idn_role_portal_code",
                table: "idn_role",
                sql: "portal_code IS NULL OR portal_code IN ('BRIGADE','BATTALION_COMMAND','QUARTERMASTER','KOTE_OPERATIONS','ARMOURER','COMPANY','ADJUTANT','INSPECTION_AUDIT','AMMUNITION','PRIVATE_ARMS','SOLDIER')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_idn_role_portal_code",
                table: "idn_role");

            migrationBuilder.AddCheckConstraint(
                name: "ck_idn_role_portal_code",
                table: "idn_role",
                sql: "portal_code IS NULL OR portal_code IN ('BRIGADE','BATTALION_COMMAND','QUARTERMASTER','KOTE_OPERATIONS','ARMOURER','COMPANY')");
        }
    }
}
