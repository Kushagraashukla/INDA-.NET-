using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Creates the trigger of <c>idn_role</c> again after <see cref="KotePortalsAndRoles"/> rebuilt the table (a rebuilt SQLite table
    /// loses its triggers). Literal copy of the SchemaSql statement. No model change.
    /// </summary>
    public partial class KotePortalsAndRolesSchemaObjects : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_idn_role_no_delete;");
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_idn_role_no_delete BEFORE DELETE ON idn_role
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'idn_role: record cannot be deleted; deactivate or cancel it instead');
                END;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            throw new InvalidOperationException("This migration cannot be rolled back; restore the verified backup taken before the upgrade instead.");
        }
    }
}
