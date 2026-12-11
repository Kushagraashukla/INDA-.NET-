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
    ];
}
