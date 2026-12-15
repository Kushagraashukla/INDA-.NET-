namespace Inventory.Application.Common.Security;

/// <summary>
/// The fixed permission catalogue seeded into <c>idn_permission</c> (DATABASE_DESIGN T19).
/// Codes marked "design" are the examples named in the design; the others are provisional
/// codes for the use cases implemented so far and are extended module by module.
/// </summary>
public static class PermissionCatalog
{
    public const string SettingsManage = "adm.settings.manage";
    public const string BackupRestore = "adm.backup.restore";      // design
    public const string OrganizationManage = "org.manage";         // design
    public const string PersonnelManage = "per.manage";
    public const string UserManage = "idn.user.manage";
    public const string RoleManage = "idn.role.manage";
    public const string CatalogueManage = "inv.catalogue.manage";
    public const string AuthorizationManage = "inv.authorization.manage";
    public const string StockView = "inv.stock.view";
    public const string DocumentCreate = "trx.document.create";    // design
    public const string DocumentPost = "trx.document.post";        // design
    public const string ApprovalDecide = "apr.decide";             // design
    public const string ReportGenerate = "rpt.generate";           // design
    public const string PeriodManage = "trx.period.manage";
    public const string LedgerIntegrity = "trx.integrity.manage";
    public const string AssignmentManage = "asg.manage";
    public const string ApprovalRuleManage = "apr.rule.manage";
    public const string MaintenanceManage = "mnt.manage";
    public const string MaintenanceRecord = "mnt.record";
    public const string ReconciliationRecord = "rec.record";
    public const string AuditView = "aud.view";
    public const string DemandRaise = "dmd.raise";
    public const string MaintenanceCertify = "mnt.certify";
    public const string TrainingRecord = "trn.record";
    public const string PrivateArmsRecord = "pvt.record";
    public const string AmmunitionAccount = "amm.account";
    public const string BoardOrder = "rec.board.order";

    /// <summary>Every permission: code, owning module code (T19 check list) and description.</summary>
    public static IReadOnlyList<(string Code, string Module, string Description)> All { get; } =
    [
        (SettingsManage, "ADM", "Maintain settings, terminology and lookup lists"),
        (BackupRestore, "ADM", "Restore the database from a backup"),
        (OrganizationManage, "ORG", "Maintain hierarchy levels, units, locations, stores and appointments"),
        (PersonnelManage, "PER", "Maintain personnel records, postings, appointment holders, teams and flags"),
        (UserManage, "IDN", "Create user accounts, reset passwords and enable or disable accounts"),
        (RoleManage, "IDN", "Maintain roles, their permissions and role grants"),
        (CatalogueManage, "INV", "Maintain item categories, item types, serialized items and lots"),
        (AuthorizationManage, "INV", "Maintain authorized holdings"),
        (StockView, "INV", "View current stock positions"),
        (DocumentCreate, "TRX", "Create transaction documents"),
        (DocumentPost, "TRX", "Post transaction documents"),
        (ApprovalDecide, "APR", "Decide approval steps"),
        (ReportGenerate, "RPT", "Generate reports"),
        (PeriodManage, "TRX", "Create and close accounting periods and request their re-opening"),
        (LedgerIntegrity, "TRX", "Check holdings against the ledger and rebuild the holdings projection"),
        (AssignmentManage, "ASG", "Issue items on assignment and record their return"),
        (ApprovalRuleManage, "APR", "Maintain the approval matrix"),
        (MaintenanceManage, "MNT", "Maintain inspection types, checklist templates and schedules"),
        (MaintenanceRecord, "MNT", "Record inspections, defects and maintenance cases"),
        (ReconciliationRecord, "REC", "Record stock verifications and work on discrepancies"),
        (AuditView, "AUD", "View the audit trail and security events"),
        (DemandRaise, "DMD", "Raise, correct, submit and cancel demands of a unit"),
        (PrivateArmsRecord, "REC", "Register privately owned arms and record their deposit and withdrawal (Kote SOP W-20)"),
        (BoardOrder, "REC", "Order a board or investigation: only the commanding officer's order opens one (Kote SOP REQ-03-06)"),
        (AmmunitionAccount, "TRX", "Post receipts, issues, returns and transfers of ammunition: the ammunition account is kept by the ammunition custodian only (Kote SOP #68, REQ-03-03)"),
        (TrainingRecord, "MNT", "Record training firings: orders, pre/post-training inspections, issue and return of rounds, reconciliation"),
        (MaintenanceCertify, "MNT", "Certify serviceability: ask for return to service or close a case as not rectifiable (armourer / technical authority only; Kote SOP #137)"),
    ];
}
