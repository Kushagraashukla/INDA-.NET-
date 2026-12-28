namespace Inventory.Desktop.Services;

/// <summary>
/// What the signed-in account may do in the working unit, derived from its own grants as returned by
/// <c>GET /api/session/me</c> (role permissions + organizational scope). The API stays the authority:
/// a capability only decides what the screens offer; every action is still authorized by the server.
/// </summary>
public enum Capability
{
    /// <summary><c>inv.stock.view</c> on the working unit.</summary>
    StockView,

    /// <summary><c>trx.document.create</c> and <c>inv.stock.view</c> on the working unit (receipts, issues, returns).</summary>
    RecordStock,

    /// <summary><c>apr.decide</c> on the working unit.</summary>
    ApprovalDecide,

    /// <summary><c>per.manage</c> or <c>asg.manage</c> on the working unit.</summary>
    PersonnelView,

    /// <summary><c>per.manage</c> on the working unit (register people, postings).</summary>
    PersonnelManage,

    /// <summary><c>mnt.record</c> or <c>mnt.manage</c> installation-wide (defect and case lists).</summary>
    MaintenanceView,

    /// <summary><c>mnt.record</c> on the working unit (inspections).</summary>
    MaintenanceRecord,

    /// <summary><c>rec.record</c> or <c>inv.stock.view</c> on the working unit.</summary>
    ReconciliationView,

    /// <summary><c>rec.record</c> on the working unit (stock checks, notes, resolutions).</summary>
    ReconciliationRecord,

    /// <summary><c>pvt.record</c> on the working unit (register private arms, record deposits and withdrawals).</summary>
    PrivateArmsRecord,

    /// <summary><c>mnt.manage</c> installation-wide (inspection types and checklists).</summary>
    MaintenanceManage,

    /// <summary><c>rec.board.order</c> on the working unit (the Commanding Officer orders boards).</summary>
    BoardOrder,

    /// <summary><c>trn.record</c> on the working unit (training firings).</summary>
    TrainingRecord,

    /// <summary><c>rpt.generate</c> on the working unit.</summary>
    Reports,

    /// <summary><c>trx.period.manage</c> on the working unit.</summary>
    PeriodManage,

    /// <summary><c>inv.catalogue.manage</c> installation-wide.</summary>
    CatalogueManage,

    /// <summary><c>apr.rule.manage</c> installation-wide.</summary>
    ApprovalRuleManage,

    /// <summary><c>org.manage</c> installation-wide.</summary>
    OrganizationManage,

    /// <summary><c>idn.user.manage</c> installation-wide.</summary>
    UserManage,

    /// <summary><c>idn.role.manage</c> installation-wide.</summary>
    RoleManage,

    /// <summary><c>adm.settings.manage</c> installation-wide.</summary>
    SettingsManage,

    /// <summary><c>aud.view</c> installation-wide.</summary>
    AuditView,

    /// <summary><c>adm.backup.restore</c> installation-wide.</summary>
    BackupRestore,

    /// <summary><c>dmd.raise</c> on the working unit (raise and correct demands).</summary>
    DemandRaise,

    /// <summary>Any permanent-issue duty besides raising: reserve, voucher, verify, acknowledge, account or mark urgent (<c>dmd.reserve</c>, <c>hnd.*</c>, <c>dmd.urgent</c>).</summary>
    IssueDesk,

    /// <summary><c>hnd.witness</c> on the working unit (the Havildar witnessing the handover).</summary>
    HandoverWitness,

    /// <summary><c>dmd.roster.manage</c> on the working unit (the Adjutant's leave roster).</summary>
    RosterManage,

    /// <summary><c>amm.account</c> on the working unit (the Ammunition Custodian portal).</summary>
    AmmunitionAccount,

    /// <summary><c>duty.raise</c> on the working unit (the Company Havildar's duty indents, W2).</summary>
    DutyRaise,

    /// <summary><c>duty.issue</c> on the working unit (the Kote NCO's duty issue and return desk, W2).</summary>
    DutyIssue,

    /// <summary><c>duty.verify</c> on the working unit (the Kote JCO's counter-check and day-close, W2).</summary>
    DutyVerify,

    /// <summary><c>duty.direct</c>: the Company NCO's daily issue and takeback.</summary>
    DutyDirect,

    /// <summary><c>duty.sheet.approve</c>: the Company JCO's approval of the daily sheet.</summary>
    DutySheetApprove,

    /// <summary><c>rcp.register</c> on the working unit (the Quartermaster registers expected receipts, Workflow 5).</summary>
    ReceiptRegister,

    /// <summary><c>rcp.catalogue.create</c> on the working unit (the Quartermaster adds a new item from the expected-receipt form).</summary>
    ReceiptCatalogueCreate,

    /// <summary><c>rcp.enter</c> on the working unit (the Kote NCO prepares the receipt voucher).</summary>
    ReceiptEnter,

    /// <summary><c>rcp.accept</c> on the working unit (the Quartermaster accepts a certified receipt).</summary>
    ReceiptAccept,

    /// <summary><c>rcp.custody</c> on the working unit (the Kote JCO takes custody).</summary>
    ReceiptCustody,

    /// <summary>The account is linked to a person record (a soldier sees their own items on charge).</summary>
    OwnCharge,
}
