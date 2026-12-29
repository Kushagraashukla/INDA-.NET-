using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Assignments;
using Inventory.Domain.Modules.Audit;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Maintenance;
using Inventory.Domain.Modules.Reconciliation;
using Inventory.Domain.Modules.Reporting;

namespace Inventory.Application.Modules.Reporting;

/// <summary>
/// Report codes (<c>rpt_generated_report.report_code</c>). Contents are clean provisional defaults
/// (PD-05, OQ-08): no client paper format has been supplied; titles and column labels can be
/// renamed through terminology (<c>adm_term</c> keys <c>report.&lt;CODE&gt;.title</c> and
/// <c>report.column.&lt;key&gt;</c>) without code changes.
/// </summary>
public static class ReportCodes
{
    public const string ParadeState = "PARADE_STATE";
    public const string InOutRegister = "IN_OUT_REGISTER";
    public const string Holdings = "HOLDINGS";
    public const string UnitHoldings = "UNIT_HOLDINGS";
    public const string SerialRegister = "SERIAL_REGISTER";
    public const string AssignmentRegister = "ASSIGNMENT_REGISTER";
    public const string Maintenance = "MAINTENANCE";
    public const string Inspection = "INSPECTION";
    public const string Defects = "DEFECTS";
    public const string Discrepancy = "DISCREPANCY";
    public const string ApprovalHistory = "APPROVAL_HISTORY";
    public const string AuditTrail = "AUDIT_TRAIL";
    public const string SecurityEvents = "SECURITY_EVENTS";
    public const string WeeklyReturn = "WEEKLY_RETURN";
    public const string DemandRegister = "DEMAND_REGISTER";
    public const string DispatchRegister = "DISPATCH_REGISTER";
    public const string InTransit = "IN_TRANSIT";
    public const string AcceptancePending = "ACCEPTANCE_PENDING";
    public const string VoucherRegister = "VOUCHER_REGISTER";
    public const string CondemnationRegister = "CONDEMNATION_REGISTER";
    public const string LossRegister = "LOSS_REGISTER";
    public const string HandoverRegister = "HANDOVER_REGISTER";
    public const string DailySummary = "DAILY_SUMMARY";
    public const string DocumentLibrary = "DOCUMENT_LIBRARY";
    public const string AmmunitionAccount = "AMMUNITION_ACCOUNT";
    public const string TrainingRegister = "TRAINING_REGISTER";
    public const string PrivateArmsRegister = "PRIVATE_ARMS_REGISTER";
    public const string PrivateArmsMovements = "PRIVATE_ARMS_MOVEMENTS";
    public const string AuditChecks = "AUDIT_CHECKS";
    public const string AuditPack = "AUDIT_PACK";
    public const string AccountReconciliation = "ACCOUNT_RECONCILIATION";
    public const string AnnexA = "ANNEX_A";
    public const string AnnexF = "ANNEX_F";
    public const string BoardRegister = "BOARD_REGISTER";
    public const string RegisterMap = "REGISTER_MAP";
    public const string AnnexC = "ANNEX_C";
    public const string AnnexD = "ANNEX_D";
    public const string AnnexE = "ANNEX_E";
    public const string PendingTracker = "PENDING_TRACKER";
    public const string Calendar = "CALENDAR";
    public const string ControlPoints = "CONTROL_POINTS";
    public const string MonthlyDashboard = "MONTHLY_DASHBOARD";
    public const string AuthorisationRegister = "AUTHORISATION_REGISTER";
    public const string InspectionChecklist = "INSPECTION_CHECKLIST";
    public const string StockVerificationCertificate = "STOCK_VERIFICATION_CERTIFICATE";

    public static IReadOnlyList<string> All { get; } =
    [
        ParadeState, InOutRegister, Holdings, UnitHoldings, SerialRegister, AssignmentRegister, Maintenance, Inspection,
        Defects, Discrepancy, ApprovalHistory, AuditTrail, SecurityEvents, WeeklyReturn,
        DemandRegister, DispatchRegister, InTransit, AcceptancePending, VoucherRegister, CondemnationRegister, LossRegister, HandoverRegister, DailySummary, DocumentLibrary, AmmunitionAccount, TrainingRegister, PrivateArmsRegister, PrivateArmsMovements, AuditChecks, AuditPack,
        AccountReconciliation, AnnexA, AnnexF, BoardRegister, RegisterMap, AnnexC, AnnexD, AnnexE, PendingTracker, Calendar, ControlPoints, MonthlyDashboard, AuthorisationRegister,
        InspectionChecklist, StockVerificationCertificate,
    ];

    /// <summary>Reports over the audit trail need the audit permission installation-wide as well.</summary>
    public static bool IsAuditReport(string code) => code is AuditTrail or SecurityEvents or AuditChecks or AuditPack or ControlPoints;
}

/// <summary>A demand with its current stage (for the demand register).</summary>
public sealed record DemandReportRow(
    Guid Id, string Number, Guid UnitId, string StatusCode, string Purpose, DateTime CreatedAt, DateTime? SubmittedAt, string? MakerName,
    int LineCount, int Quantity, int? StepNo, int? StepCount, string? StepActionCode, string? StepRoleName);

/// <summary>A posted dispatch with its receipt, if any (for the dispatch register).</summary>
public sealed record DispatchReportRow(
    Guid Id, string Number, DateTime EffectiveAt, Guid FromStoreId, Guid ToStoreId, int Quantity, string? AuthorityReference,
    string? ReceiptNumber, string? ReceiptStatus, string? AcknowledgedBy, DateTime? AcknowledgedAt, bool Reversed);

/// <summary>A posted document with its authority and voucher references and who acknowledged it (supporting vouchers register).</summary>
public sealed record VoucherReportRow(
    Guid Id, string Number, string KindCode, Guid UnitId, DateTime EffectiveAt, DateTime CreatedAt, string? AuthorityReference, string? SourceReference,
    Guid? FromStoreId, Guid? ToStoreId, int Quantity, string? MakerName, string? AcknowledgedBy, DateTime? AcknowledgedAt, bool Reversed,
    string? Purpose = null, string? ResponsiblePerson = null, DateTime? ReconciledAt = null, DateTime? ClosedAt = null);

/// <summary>An appointment handover with both holders, the count and the decision (handover register and Annex A).</summary>
public sealed record HandoverReportRow(
    Guid Id, string Number, Guid UnitId, string Appointment, string Outgoing, string Incoming, string AuthorityReference, string StatusCode, DateTime InitiatedAt,
    string? VerificationNumber, DateTime? DecidedAt, string? Remarks);

/// <summary>A training firing with rounds issued, expended and returned (training expenditure register).</summary>
public sealed record FiringReportRow(
    string Number, Guid UnitId, DateTime TrainingDate, string Purpose, string AuthorityReference, string StatusCode, string? PreInspection, string? PostInspection,
    string? IssueDocument, string? ReturnDocument, int? Issued, int? Expended, int? Returned, string? PreCleaning = null, string? PostCleaning = null);

/// <summary>A board ordered by the Commanding Officer (Board of Survey file / investigation proceedings file).</summary>
public sealed record BoardReportRow(string Number, Guid UnitId, string KindCode, string Purpose, string OrderReference, string StatusCode, DateTime OrderedAt, DateTime? ClosedAt, string? Findings);

/// <summary>One version of a controlled document (document library).</summary>
public sealed record ControlledDocumentRow(
    string DocumentCode, int VersionNo, string Title, string CategoryCode, string StatusCode, DateTime IssuedOn, DateTime? ReviewDueOn, string Summary, string? ProposedBy = null);

/// <summary>A private arm with its current whereabouts (register 14) and one movement of it (register 15).</summary>
public sealed record PrivateArmReportRow(
    Guid Id, string Number, Guid UnitId, string Owner, string Description, string SerialNumber, string LicenceReference, string StatusCode, string? LastMovement);

public sealed record PrivateArmMovementReportRow(string ArmNumber, string Owner, string SerialNumber, string KindCode, DateTime MovedAt, string? RecordedBy, string? Remarks);

/// <summary>A loss or damage report with its inquiry and outcome (loss and damage register).</summary>
public sealed record LossReportRow(
    Guid Id, string Number, Guid UnitId, Guid ItemTypeId, Guid? SerializedItemId, int Quantity, string KindCode, DateTime DiscoveredAt, DateTime ReportedAt,
    string? ReportedBy, string StatusCode, DateTime? InquiryOrderedAt, DateTime? ClosedAt, string Circumstances, string? Findings);

/// <summary>A decision of the monthly review that is being tracked as an action (Annex E).</summary>
public sealed record ReviewActionRow(
    Guid Id, string Number, Guid UnitId, string ReviewMonth, string Decision, string Owner, DateOnly TargetDate, string StatusCode, DateTime RecordedAt, DateTime? CompletedAt, string? CompletionRemarks,
    string KindCode = "REVIEW", string? Observation = null, string? Risk = null, string? InspectionNumber = null, string? ReviewedBy = null, DateTime? ReviewedAt = null);

/// <summary>A condemnation proposal with who proposed and its outcome (condemnation register).</summary>
public sealed record CondemnationReportRow(
    Guid Id, string Number, Guid SerializedItemId, DateTime ProposedAt, string? ProposedBy, string StatusCode, DateTime? DecidedAt, string Reason);

/// <summary>A posted receipt against a dispatch (for the acceptance-pending report).</summary>
public sealed record DispatchReceiptRow(Guid Id, string Number, Guid ToStoreId, DateTime EffectiveAt);

/// <summary>One column of a report section; numeric columns are right-aligned and may be totalled.</summary>
public sealed record ReportColumn(string Key, string Label, bool Numeric = false);

/// <summary>A titled table. Cells are <see cref="string"/>, <see cref="int"/>, <see cref="long"/> or null.</summary>
public sealed record ReportSection(string Heading, IReadOnlyList<ReportColumn> Columns, IReadOnlyList<IReadOnlyList<object?>> Rows, IReadOnlyList<object?>? Totals = null);

/// <summary>Renderer-independent report: the PDF and the workbook are produced from the same instance, so figures always agree.</summary>
public sealed record ReportDocument(string Title, IReadOnlyList<KeyValuePair<string, string>> Header, IReadOnlyList<ReportSection> Sections);

/// <summary>Renders a <see cref="ReportDocument"/> to one output format (PDF or XLSX).</summary>
public interface IReportRenderer
{
    string FormatCode { get; }

    string FileExtension { get; }

    string ContentType { get; }

    byte[] Render(ReportDocument document);
}

/// <summary>A posted document line with its header fields, for registers and returns.</summary>
public sealed record MovementLine(
    Guid DocumentId,
    string DocumentNumber,
    string DocumentKindCode,
    Guid UnitId,
    DateTime EffectiveAt,
    Guid ItemTypeId,
    Guid? SerializedItemId,
    Guid? LotId,
    int Quantity,
    Guid? PersonId,
    Guid? TeamId,
    int? QuantityReturned,
    int? QuantityExpended,
    int? CasesDeposited,
    Guid? FromStoreId,
    Guid? ToStoreId);

public sealed record ItemTypeInfo(Guid Id, string CategoryName, string ItemCode, string Nomenclature, bool IsSerialized, bool IsLotTracked, bool IsAmmunition = false);

public sealed record SerialInfo(Guid Id, Guid ItemTypeId, string SerialNumber, string ChargeStatusCode, string ServiceabilityCode);

public sealed record LotInfo(Guid Id, string LotNumber, DateOnly? ExpiryDate);

/// <summary>Display names used by every report (small master tables, loaded once per generation).</summary>
public sealed class ReportNames
{
    public required IReadOnlyDictionary<Guid, (string Code, string Name, Guid? ParentId)> Units { get; init; }

    public required IReadOnlyDictionary<Guid, (string Code, string Name, Guid UnitId)> Stores { get; init; }

    public required IReadOnlyDictionary<Guid, string> Persons { get; init; }

    public required IReadOnlyDictionary<Guid, string> Teams { get; init; }

    public required IReadOnlyDictionary<Guid, string> Appointments { get; init; }

    public required IReadOnlyDictionary<Guid, string> Users { get; init; }

    public required IReadOnlyDictionary<Guid, ItemTypeInfo> ItemTypes { get; init; }

    public required IReadOnlyDictionary<Guid, SerialInfo> Serials { get; init; }

    public required IReadOnlyDictionary<Guid, LotInfo> Lots { get; init; }

    public required IReadOnlyDictionary<Guid, string> InspectionTypes { get; init; }
}

public sealed record ReportListItem(
    Guid Id, string ReportCode, Guid UnitId, DateTime AsOfAt, string OutputFormatCode, DateTime GeneratedAt, Guid GeneratedByUserId,
    long LedgerWatermark, string FileName, string ContentSha256, Guid? SupersedesReportId);

/// <summary>Reporting data port: read models for report generation and the append-only report register.</summary>
public interface IReportingData
{
    Task<IReadOnlyList<Guid>> GetSubtreeUnitIdsAsync(Guid unitId, CancellationToken cancellationToken);

    /// <summary>Highest ledger <c>entry_seq</c> and audit <c>entry_id</c> now (0 when empty).</summary>
    Task<(long Ledger, long Audit)> GetWatermarksAsync(CancellationToken cancellationToken);

    /// <summary>Ledger positions (non-zero) from entries effective at or before <paramref name="asOfUtc"/> and within the watermark (§7.3).</summary>
    Task<IReadOnlyList<LedgerPosition>> GetPositionsAsync(DateTime asOfUtc, long ledgerWatermark, CancellationToken cancellationToken);

    Task<ReportNames> GetNamesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<ItemAuthorization>> GetAuthorizationsAsync(IReadOnlyCollection<Guid> unitIds, DateOnly date, CancellationToken cancellationToken);

    /// <summary>Lines of POSTED documents of the units, effective in [from, to).</summary>
    Task<IReadOnlyList<MovementLine>> GetPostedLinesAsync(IReadOnlyCollection<Guid> unitIds, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken);

    Task<IReadOnlyList<Assignment>> GetAssignmentsAsync(IReadOnlyCollection<Guid> unitIds, CancellationToken cancellationToken);

    Task<IReadOnlyList<Inspection>> GetInspectionsAsync(IReadOnlyCollection<Guid> unitIds, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken);

    Task<IReadOnlyList<InspectionItem>> GetInspectionItemsAsync(IReadOnlyCollection<Guid> inspectionIds, CancellationToken cancellationToken);

    Task<IReadOnlyList<InspectionResponse>> GetInspectionResponsesAsync(IReadOnlyCollection<Guid> inspectionItemIds, CancellationToken cancellationToken);

    Task<IReadOnlyList<ChecklistTemplate>> GetChecklistTemplatesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<ChecklistItem>> GetChecklistItemsAsync(IReadOnlyCollection<Guid> templateIds, CancellationToken cancellationToken);

    Task<IReadOnlyList<InspectionSchedule>> GetSchedulesAsync(IReadOnlyCollection<Guid> unitIds, CancellationToken cancellationToken);

    Task<IReadOnlyList<Defect>> GetDefectsAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken);

    Task<IReadOnlyList<MaintenanceCase>> GetCasesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<Discrepancy>> GetDiscrepanciesAsync(IReadOnlyCollection<Guid> unitIds, CancellationToken cancellationToken);

    Task<IReadOnlyList<Verification>> GetVerificationsAsync(IReadOnlyCollection<Guid> unitIds, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken);

    Task<IReadOnlyList<CountLine>> GetCountLinesAsync(IReadOnlyCollection<Guid> verificationIds, CancellationToken cancellationToken);

    Task<IReadOnlyList<VerificationMember>> GetVerificationMembersAsync(IReadOnlyCollection<Guid> verificationIds, CancellationToken cancellationToken);

    Task<IReadOnlyList<(ApprovalRequest Request, IReadOnlyList<ApprovalRequestStep> Steps)>> GetApprovalHistoryAsync(
        IReadOnlyCollection<Guid> unitIds, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken);

    Task<IReadOnlyList<AuditEntry>> GetAuditEntriesAsync(DateTime fromUtc, DateTime toUtc, long maxEntryId, CancellationToken cancellationToken);

    Task<IReadOnlyList<SecurityEvent>> GetSecurityEventsAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken);

    /// <summary>Demands of the units created in the range (newest request's current step included).</summary>
    Task<IReadOnlyList<DemandReportRow>> GetDemandRowsAsync(IReadOnlyCollection<Guid> unitIds, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken);

    /// <summary>Posted dispatches (transfers sent in transit) effective in the range, any store; the builder applies the store scope.</summary>
    Task<IReadOnlyList<DispatchReportRow>> GetDispatchRowsAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken);

    /// <summary>Posted documents of the units effective in the range with references and acknowledgement (supporting vouchers register).</summary>
    Task<IReadOnlyList<VoucherReportRow>> GetVoucherRowsAsync(IReadOnlyCollection<Guid> unitIds, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken);

    /// <summary>Training firings of the units held in the range (training expenditure register).</summary>
    Task<IReadOnlyList<FiringReportRow>> GetFiringRowsAsync(IReadOnlyCollection<Guid> unitIds, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken);

    /// <summary>All versions of all controlled documents of the units.</summary>
    Task<IReadOnlyList<ControlledDocumentRow>> GetControlledDocumentRowsAsync(IReadOnlyCollection<Guid> unitIds, CancellationToken cancellationToken);

    /// <summary>Private arms of the units (register 14).</summary>
    Task<IReadOnlyList<PrivateArmReportRow>> GetPrivateArmRowsAsync(IReadOnlyCollection<Guid> unitIds, CancellationToken cancellationToken);

    /// <summary>Deposits and withdrawals of private arms of the units in the range (register 15).</summary>
    Task<IReadOnlyList<PrivateArmMovementReportRow>> GetPrivateArmMovementRowsAsync(IReadOnlyCollection<Guid> unitIds, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken);

    /// <summary>Handovers of the units begun in the range (handover register).</summary>
    /// <summary>Active appointments of the units that nobody holds today (SOP section 15: no vacant critical appointment).</summary>
    Task<IReadOnlyList<string>> GetVacantAppointmentsAsync(IReadOnlyCollection<Guid> unitIds, DateOnly today, CancellationToken cancellationToken);

    Task<IReadOnlyList<HandoverReportRow>> GetHandoverRowsAsync(IReadOnlyCollection<Guid> unitIds, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken);

    /// <summary>Loss and damage reports of the units discovered in the range (loss and damage register).</summary>
    Task<IReadOnlyList<ReviewActionRow>> GetReviewActionRowsAsync(IReadOnlyCollection<Guid> unitIds, CancellationToken cancellationToken);

    Task<IReadOnlyList<BoardReportRow>> GetBoardRowsAsync(IReadOnlyCollection<Guid> unitIds, CancellationToken cancellationToken);

    /// <summary>Loss and damage reports with who reported them.</summary>
    Task<IReadOnlyList<LossReportRow>> GetLossReportRowsAsync(IReadOnlyCollection<Guid> unitIds, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken);

    /// <summary>Condemnation proposals made in the range (condemnation register).</summary>
    Task<IReadOnlyList<CondemnationReportRow>> GetCondemnationRowsAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken);

    /// <summary>Posted, unreversed receipts against a dispatch, any store; the builder applies the store scope.</summary>
    Task<IReadOnlyList<DispatchReceiptRow>> GetDispatchReceiptsAsync(CancellationToken cancellationToken);

    /// <summary>Terminology overrides for report labels (<c>report.*</c> keys) in a language.</summary>
    Task<IReadOnlyDictionary<string, string>> GetReportTermsAsync(string languageCode, CancellationToken cancellationToken);

    Task<GeneratedReport?> FindReportAsync(Guid id, CancellationToken cancellationToken);

    Task<GeneratedReportContent?> FindContentAsync(Guid reportId, CancellationToken cancellationToken);

    /// <summary>§9.3: a ledger entry effective at or before the report's as-of time was posted after it was generated.</summary>
    Task<bool> IsAffectedByLaterEntriesAsync(DateTime asOfUtc, long ledgerWatermark, CancellationToken cancellationToken);

    Task<(IReadOnlyList<ReportListItem> Items, int Total)> ListReportsAsync(
        IReadOnlyCollection<Guid> unitIds, string? reportCode, int skip, int take, CancellationToken cancellationToken);

    void Add(object entity);
}
