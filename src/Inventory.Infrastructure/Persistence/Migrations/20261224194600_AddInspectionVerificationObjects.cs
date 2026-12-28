using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Companion of AddInspectionVerification: the no-delete triggers of the five working tables and the append-only triggers of the event
    /// history (literal copy of the matching <c>SchemaSql</c> triggers). Additive: every trigger is on a new table.
    /// </summary>
    public partial class AddInspectionVerificationObjects : Migration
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

            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_ver_observation_no_delete;");
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_ver_observation_no_delete BEFORE DELETE ON ver_observation
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'ver_observation: record cannot be deleted; deactivate or cancel it instead');
                END;
                """);

            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_ver_exception_no_delete;");
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_ver_exception_no_delete BEFORE DELETE ON ver_exception
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'ver_exception: record cannot be deleted; deactivate or cancel it instead');
                END;
                """);

            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_ver_event_no_update;");
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_ver_event_no_update BEFORE UPDATE ON ver_event
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'ver_event: append-only record cannot be changed or deleted');
                END;
                """);

            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_ver_event_no_delete;");
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_ver_event_no_delete BEFORE DELETE ON ver_event
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'ver_event: append-only record cannot be changed or deleted');
                END;
                """);


            // Literal copy of the matching SchemaSql trigger: authority entries are withdrawn or expire, never deleted.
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
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_ver_authority_no_delete;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_ver_schedule_no_delete;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_ver_occurrence_no_delete;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_ver_response_no_delete;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_ver_observation_no_delete;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_ver_exception_no_delete;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_ver_event_no_update;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_ver_event_no_delete;");
        }
    }
}
