using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Companion of AddInspectionTeamWorkflow: SQLite rebuilds ver_schedule, ver_occurrence, ver_response and ver_authority there, which drops their
    /// no-delete triggers. Literal copy of the triggers created by AddInspectionVerificationObjects.
    /// </summary>
    public partial class AddInspectionTeamWorkflowObjects : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_ver_schedule_no_delete;");
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_ver_schedule_no_delete BEFORE DELETE ON ver_schedule
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'ver_schedule: record cannot be deleted; deactivate or cancel it instead');
                END;
                """);

            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_ver_occurrence_no_delete;");
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_ver_occurrence_no_delete BEFORE DELETE ON ver_occurrence
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'ver_occurrence: record cannot be deleted; deactivate or cancel it instead');
                END;
                """);

            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_ver_response_no_delete;");
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_ver_response_no_delete BEFORE DELETE ON ver_response
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'ver_response: record cannot be deleted; deactivate or cancel it instead');
                END;
                """);

            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_ver_authority_no_delete;");
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_ver_authority_no_delete BEFORE DELETE ON ver_authority
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'ver_authority: record cannot be deleted; deactivate or cancel it instead');
                END;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_ver_schedule_no_delete;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_ver_occurrence_no_delete;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_ver_response_no_delete;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_ver_authority_no_delete;");
        }
    }
}
