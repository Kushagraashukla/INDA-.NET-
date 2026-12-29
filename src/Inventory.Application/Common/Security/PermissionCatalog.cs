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
    /// <summary>W4 step 1: anyone in the chain (the Company Havildar, the Kote NCO) may report a defect on an item of their unit; classifying and every other maintenance record stay with <c>mnt.record</c> and <c>mnt.certify</c>.</summary>
    public const string DefectReport = "mnt.defect.report";
    public const string TrainingRecord = "trn.record";
    public const string PrivateArmsRecord = "pvt.record";
    public const string AmmunitionAccount = "amm.account";
    public const string AmmunitionRequire = "amm.require";
    public const string AmmunitionApprove = "amm.approve";
    public const string AmmunitionReceive = "amm.receive";
    public const string AmmunitionReconcile = "amm.reconcile";
    public const string AmmunitionVerify = "amm.verify";
    public const string AmmunitionView = "amm.view";
    public const string BoardOrder = "rec.board.order";
    public const string DemandReserve = "dmd.reserve";
    public const string DemandUrgent = "dmd.urgent";
    public const string RosterManage = "dmd.roster.manage";
    public const string HandoverPrepare = "hnd.prepare";
    public const string HandoverVerify = "hnd.verify";
    public const string HandoverAcknowledge = "hnd.acknowledge";
    public const string HandoverWitness = "hnd.witness";
    public const string HandoverAccount = "hnd.account";

    // W2 daily duty issue and return: narrow permissions, so no one needs the general document-post permission.
    public const string DutyRaise = "duty.raise";
    public const string DutyIssue = "duty.issue";
    public const string DutyVerify = "duty.verify";
    public const string DutyAcknowledge = "duty.acknowledge";
    public const string ReceiptRegister = "rcp.register";
    public const string ReceiptEnter = "rcp.enter";
    public const string ReceiptAccept = "rcp.accept";
    public const string ReceiptCustody = "rcp.custody";
    public const string ReceiptCatalogueCreate = "rcp.catalogue.create";

    // W3 return / take back an item.
    public const string ReturnRaise = "ret.raise";
    public const string ReturnReceive = "ret.receive";
    public const string ReturnVerify = "ret.verify";
    public const string ReturnAcknowledge = "ret.acknowledge";
    public const string ReturnAccount = "ret.account";

    // W6 transfer (inter-unit, to company, temporary custody).
    public const string RepairTakeIn = "rpr.take_in";
    public const string RepairReview = "rpr.review";
    public const string RepairDemand = "rpr.demand";
    public const string RepairApprove = "rpr.approve";
    public const string TransferRaise = "trf.raise";
    public const string TransferApprove = "trf.approve";
    public const string TransferPrepare = "trf.prepare";
    public const string TransferVerify = "trf.verify";
    public const string TransferReceive = "trf.receive";
    public const string TransferAccount = "trf.account";

    // Inspection & Verification: three separate responsibilities. Holding one never implies another; independence rules are enforced in the service.
    public const string VerificationCoordinate = "ver.coordinate";
    public const string VerificationInspect = "ver.inspect";
    public const string VerificationReview = "ver.review";
    public const string VerificationPrecheck = "ver.precheck";
    public const string VerificationSchedule = "ver.schedule.manage";
    public const string VerificationSpecial = "ver.special";
    public const string VerificationView = "ver.view";
    public const string VerificationVerify = "ver.verify";
    public const string VerificationOwnActions = "ver.action.own";
    public const string VerificationAuthority = "ver.authority.manage";

    /// <summary>W2 routine daily issue and takeback recorded directly by the Company NCO (no per-transaction approval).</summary>
    public const string DutyDirect = "duty.direct";

    /// <summary>W2 approval of one company's consolidated daily sheet by the Company JCO.</summary>
    public const string DutySheetApprove = "duty.sheet.approve";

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
        (DefectReport, "MNT", "Report a defect on an item of the unit (the Company Havildar or the Kote NCO, W4 step 1)"),
        (ReconciliationRecord, "REC", "Record stock verifications and work on discrepancies"),
        (AuditView, "AUD", "View the audit trail and security events"),
        (DemandRaise, "DMD", "Raise, correct, submit and cancel demands of a unit"),
        (PrivateArmsRecord, "REC", "Register privately owned arms and record their deposit and withdrawal (Kote SOP W-20)"),
        (BoardOrder, "REC", "Order a board or investigation: only the commanding officer's order opens one (Kote SOP REQ-03-06)"),
        (AmmunitionAccount, "TRX", "Post receipts, issues, returns and transfers of ammunition: the ammunition account is kept by the ammunition custodian only (Kote SOP #68, REQ-03-03)"),
        (AmmunitionRequire, "TRX", "Training authority: submit an ammunition requirement with its expenditure authority and supporting documents"),
        (AmmunitionApprove, "TRX", "Company commander: sub-unit accountability sign-off of an ammunition requirement"),
        (AmmunitionReceive, "TRX", "Receiving authority: acknowledge ammunition issued against a requirement"),
        (AmmunitionReconcile, "TRX", "Quartermaster: compare an ammunition account with the custodian's declared balance (any difference raises W7)"),
        (AmmunitionVerify, "TRX", "Designated independent check of a matched ammunition reconciliation"),
        (AmmunitionView, "TRX", "View ammunition accounts, requirements, reconciliations and their documents"),
        (TrainingRecord, "MNT", "Record training firings: orders, pre/post-training inspections, issue and return of rounds, reconciliation"),
        (DemandReserve, "DMD", "Reserve (and release) a serviceable free serial against a permanent-issue demand (Kote JCO, W1 step 4)"),
        (DemandUrgent, "DMD", "Mark a permanent-issue demand URGENT (Subedar Major, W1 step 6)"),
        (RosterManage, "DMD", "Keep the leave roster: name a delegate for an approver who is absent (Adjutant)"),
        (HandoverPrepare, "DMD", "Prepare the issue voucher against a reserved serial and the Issue Order (Kote NCO, W1 step 9)"),
        (HandoverVerify, "DMD", "Physically verify item and serial against the voucher and the Issue Order (Kote JCO, W1 step 11)"),
        (HandoverAcknowledge, "DMD", "Record the soldier's acknowledgement of custody at the counter (Kote NCO, W1 step 12)"),
        (HandoverWitness, "DMD", "Witness the soldier's acknowledgement at the handover (Company Havildar, W1 step 12)"),
        (HandoverAccount, "DMD", "Record the primary account entry for an issued item (Quartermaster, W1 step 13)"),
        (DutyRaise, "DMD", "Raise, correct, submit and cancel a daily duty indent for the unit's soldiers (Company Havildar, W2 step 1)"),
        (DutyIssue, "DMD", "Prepare duty issues and returns by serial, record return condition and interim handovers (Kote NCO, W2 steps 3 and 6)"),
        (DutyVerify, "DMD", "Counter-check duty issues and returns against the indent and close the duty day (Kote JCO, W2 steps 4, 6 and 7)"),
        (DutyAcknowledge, "DMD", "Record a soldier's acknowledgement of duty receipt at the counter (Company Havildar, W2 step 5)"),
        (ReturnRaise, "DMD", "Raise and cancel a return request for a soldier of the unit, with a reason (Company Havildar, W3 step 1)"),
        (ReturnReceive, "DMD", "Record presentation, receive the item and compare its serial, record its condition and prepare the return voucher (Kote NCO, W3 steps 2 and 3)"),
        (ReturnVerify, "DMD", "Verify and countersign the received items; never the person who received them (Kote JCO, W3 step 5)"),
        (ReturnAcknowledge, "DMD", "Record the soldier's acknowledgement of the return and the Kote's acknowledgement to the soldier (Kote NCO, W3 step 6)"),
        (ReturnAccount, "DMD", "Record the primary account entry and post the return; the system then closes the request (Quartermaster, W3 steps 7 and 8)"),
        (TransferRaise, "DMD", "Raise and cancel a transfer request with the authority reference, destination and carrier (Quartermaster, W6 step 1)"),
        (TransferApprove, "DMD", "Approve or reject a transfer request; never the person who raised it (CO, W6 step 2)"),
        (TransferPrepare, "DMD", "Prepare the dispatch voucher by serial, record the carrier taking custody and record items returned to the Kote (Kote NCO, W6 steps 3 and 4)"),
        (TransferVerify, "DMD", "Verify the dispatch voucher, never as its preparer, and report a transfer lost in transit (Kote JCO, W6 steps 3 and 5)"),
        (TransferReceive, "DMD", "Receive the transferred items at the destination and return the signed acknowledgement (consignee, W6 step 5)"),
        (TransferAccount, "DMD", "Make the primary account entry once the acknowledgement is in; the request is then closed (Quartermaster, W6 step 6)"),
        (RepairTakeIn, "MNT", "Take a faulty item into the Kote and tag it for assessment; record its dispatch to the workshop (Kote NCO, W4 steps 2 and 7)"),
        (RepairReview, "MNT", "Review the Armourer's classification and inform the Quartermaster; confirm the technical record at the end (Kote JCO, W4 steps 4 and 10)"),
        (RepairDemand, "MNT", "Raise the repair demand, track the repair case and confirm the account record at the end (Quartermaster, W4 steps 5, 8 and 10)"),
        (RepairApprove, "MNT", "Approve or reject a repair demand; never the person who raised it (CO, W4 step 6)"),
        (ReceiptRegister, "TRX", "Register an expected receipt of arms or equipment on its authority (Quartermaster, Workflow 5 step 1)"),
        (ReceiptEnter, "TRX", "Enter the received items' serials and particulars and prepare the draft receipt voucher (Kote NCO, Workflow 5 step 3)"),
        (ReceiptAccept, "TRX", "Accept a certified receipt into the primary account (Quartermaster, Workflow 5 step 5)"),
        (ReceiptCatalogueCreate, "TRX", "Add a new item to the catalogue while registering an expected receipt, and nothing else in the catalogue (Quartermaster, Workflow 5 step 1)"),
        (ReceiptCustody, "TRX", "Take custody of accepted items and record them in the Kote register (Kote JCO, Workflow 5 step 6)"),
        (DutyDirect, "DMD", "Issue weapons to the company's soldiers and take them back each day, without per-transaction approval (Company NCO, W2)"),
        (DutySheetApprove, "DMD", "Approve the company's consolidated daily issue and return sheet at the end of the day (Company JCO, W2)"),
        (MaintenanceCertify, "MNT", "Certify serviceability: ask for return to service or close a case as not rectifiable (armourer / technical authority only; Kote SOP #137)"),
        (VerificationCoordinate, "MNT", "Inspection coordinator: assign and reassign inspectors, watch due and overdue inspections, assign action owners"),
        (VerificationInspect, "MNT", "Conduct assigned inspections: complete the checklist, record observations and submit the report"),
        (VerificationPrecheck, "MNT", "Initial authority: check the documents, registers and records of assigned inspections and forward them to the inspector"),
        (VerificationReview, "MNT", "Reviewing authority: accept or return inspection reports and verify closure of corrective actions"),
        (VerificationSchedule, "MNT", "Maintain inspection schedules (type, frequency, scope, responsible appointment)"),
        (VerificationSpecial, "MNT", "Order a special or independent inspection"),
        (VerificationView, "MNT", "View the inspection register, observations and inspection reports of the unit"),
        (VerificationVerify, "MNT", "Verifying authority: verify, return or confirm closure of corrective actions (never one's own)"),
        (VerificationOwnActions, "MNT", "My Actions: open and update only the corrective actions assigned to oneself"),
        (VerificationAuthority, "MNT", "Record and withdraw the inspection authority / appointment configuration from approved orders"),
    ];
}
