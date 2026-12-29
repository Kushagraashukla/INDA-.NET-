using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Companion of AddAmmunitionAccounts: working records cannot be deleted; the ledger, approvals, acknowledgements, independent checks and the event
    /// history are append-only (history is corrected by a new entry, never by editing an old one). Additive: every trigger is on a new table.
    /// </summary>
    public partial class AddAmmunitionAccountsObjects : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_amm_account_no_delete;");
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_amm_account_no_delete BEFORE DELETE ON amm_account
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'amm_account: record cannot be deleted; deactivate or cancel it instead');
                END;
                """);

            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_amm_requirement_no_delete;");
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_amm_requirement_no_delete BEFORE DELETE ON amm_requirement
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'amm_requirement: record cannot be deleted; deactivate or cancel it instead');
                END;
                """);

            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_amm_document_ref_no_delete;");
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_amm_document_ref_no_delete BEFORE DELETE ON amm_document_ref
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'amm_document_ref: record cannot be deleted; deactivate or cancel it instead');
                END;
                """);

            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_amm_reconciliation_no_delete;");
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_amm_reconciliation_no_delete BEFORE DELETE ON amm_reconciliation
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'amm_reconciliation: record cannot be deleted; deactivate or cancel it instead');
                END;
                """);

            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_amm_approval_no_update;");
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_amm_approval_no_update BEFORE UPDATE ON amm_approval
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'amm_approval: append-only record cannot be changed or deleted');
                END;
                """);

            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_amm_approval_no_delete;");
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_amm_approval_no_delete BEFORE DELETE ON amm_approval
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'amm_approval: append-only record cannot be changed or deleted');
                END;
                """);

            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_amm_entry_no_update;");
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_amm_entry_no_update BEFORE UPDATE ON amm_entry
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'amm_entry: append-only record cannot be changed or deleted');
                END;
                """);

            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_amm_entry_no_delete;");
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_amm_entry_no_delete BEFORE DELETE ON amm_entry
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'amm_entry: append-only record cannot be changed or deleted');
                END;
                """);

            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_amm_acknowledgement_no_update;");
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_amm_acknowledgement_no_update BEFORE UPDATE ON amm_acknowledgement
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'amm_acknowledgement: append-only record cannot be changed or deleted');
                END;
                """);

            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_amm_acknowledgement_no_delete;");
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_amm_acknowledgement_no_delete BEFORE DELETE ON amm_acknowledgement
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'amm_acknowledgement: append-only record cannot be changed or deleted');
                END;
                """);

            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_amm_independent_check_no_update;");
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_amm_independent_check_no_update BEFORE UPDATE ON amm_independent_check
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'amm_independent_check: append-only record cannot be changed or deleted');
                END;
                """);

            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_amm_independent_check_no_delete;");
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_amm_independent_check_no_delete BEFORE DELETE ON amm_independent_check
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'amm_independent_check: append-only record cannot be changed or deleted');
                END;
                """);

            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_amm_event_no_update;");
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_amm_event_no_update BEFORE UPDATE ON amm_event
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'amm_event: append-only record cannot be changed or deleted');
                END;
                """);

            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_amm_event_no_delete;");
            migrationBuilder.Sql("""
                CREATE TRIGGER trg_amm_event_no_delete BEFORE DELETE ON amm_event
                FOR EACH ROW WHEN 1
                BEGIN
                    SELECT RAISE(ABORT, 'amm_event: append-only record cannot be changed or deleted');
                END;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_amm_account_no_delete;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_amm_requirement_no_delete;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_amm_document_ref_no_delete;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_amm_reconciliation_no_delete;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_amm_approval_no_update;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_amm_approval_no_delete;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_amm_entry_no_update;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_amm_entry_no_delete;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_amm_acknowledgement_no_update;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_amm_acknowledgement_no_delete;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_amm_independent_check_no_update;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_amm_independent_check_no_delete;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_amm_event_no_update;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_amm_event_no_delete;");
        }
    }
}
