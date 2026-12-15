namespace Inventory.Domain.Modules.Identity;

/// <summary>Codes allowed in <c>idn_user.status_code</c> (DATABASE_DESIGN T17).</summary>
public static class UserStatuses
{
    public const string Active = "ACTIVE";
    public const string Disabled = "DISABLED";

    public static IReadOnlyList<string> All { get; } = [Active, Disabled];
}

/// <summary>Codes allowed in <c>idn_permission.module_code</c> (DATABASE_DESIGN T19).</summary>
public static class ModuleCodes
{
    public const string Administration = "ADM";
    public const string Organization = "ORG";
    public const string Personnel = "PER";
    public const string Identity = "IDN";
    public const string Inventory = "INV";
    public const string Transactions = "TRX";
    public const string Assignments = "ASG";
    public const string Approvals = "APR";
    public const string Maintenance = "MNT";
    public const string Reconciliation = "REC";
    public const string Audit = "AUD";
    public const string Reporting = "RPT";
    public const string Demands = "DMD";

    public static IReadOnlyList<string> All { get; } =
        [Administration, Organization, Personnel, Identity, Inventory, Transactions, Assignments, Approvals,
         Maintenance, Reconciliation, Audit, Reporting, Demands];
}

/// <summary>Codes allowed in <c>idn_notification.notification_type_code</c> (DATABASE_DESIGN T22).</summary>
public static class NotificationTypes
{
    public const string ApprovalPending = "APPROVAL_PENDING";
    public const string AssignmentOverdue = "ASSIGNMENT_OVERDUE";
    public const string DiscrepancyRaised = "DISCREPANCY_RAISED";
    public const string InspectionDue = "INSPECTION_DUE";
    public const string LotExpiry = "LOT_EXPIRY";
    public const string DutyOutstanding = "DUTY_OUTSTANDING";
    public const string General = "GENERAL";

    public static IReadOnlyList<string> All { get; } =
        [ApprovalPending, AssignmentOverdue, DiscrepancyRaised, InspectionDue, LotExpiry, DutyOutstanding, General];
}

/// <summary>Codes allowed in <c>idn_notification.severity_code</c> (DATABASE_DESIGN T22).</summary>
public static class NotificationSeverities
{
    public const string Info = "INFO";
    public const string Warning = "WARNING";
    public const string Critical = "CRITICAL";

    public static IReadOnlyList<string> All { get; } = [Info, Warning, Critical];
}

/// <summary>
/// Portals (workspaces) a role belongs to (<c>idn_role.portal_code</c>). A role with a portal is a
/// <em>profile</em>: its permissions apply only while the user has selected that grant as the
/// session's active profile, so one person never acts with the combined authority of two profiles.
/// Roles without a portal (for example the setup administrator) apply whenever no profile is active.
/// </summary>
public static class PortalCodes
{
    public const string Brigade = "BRIGADE";
    public const string BattalionCommand = "BATTALION_COMMAND";
    public const string Quartermaster = "QUARTERMASTER";
    public const string KoteOperations = "KOTE_OPERATIONS";
    public const string Armourer = "ARMOURER";
    public const string Company = "COMPANY";

    // Kote SOP portals (P2, P3, P6, P8, P10); the Technical portal (P7) is the Armourer portal.
    public const string Adjutant = "ADJUTANT";
    public const string InspectionAudit = "INSPECTION_AUDIT";
    public const string Ammunition = "AMMUNITION";
    public const string PrivateArms = "PRIVATE_ARMS";
    public const string Soldier = "SOLDIER";

    public static IReadOnlyList<string> All { get; } =
        [Brigade, BattalionCommand, Quartermaster, KoteOperations, Armourer, Company, Adjutant, InspectionAudit, Ammunition, PrivateArms, Soldier];
}
