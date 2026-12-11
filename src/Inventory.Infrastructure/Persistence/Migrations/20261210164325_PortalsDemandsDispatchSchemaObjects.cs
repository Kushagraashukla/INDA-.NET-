using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Creates every trigger and expression index again after <see cref="PortalsDemandsDispatch"/>
    /// rebuilt tables (a rebuilt SQLite table loses them, §10.4). No model change.
    /// </summary>
    public partial class PortalsDemandsDispatchSchemaObjects : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            PortalsDemandsDispatchStatements.Apply(migrationBuilder);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            throw new InvalidOperationException(
                "This migration cannot be rolled back; restore the verified backup taken before the upgrade instead.");
        }
    }
}
