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

    public static IReadOnlyList<string> All { get; } =
    [
        ParadeState, InOutRegister, Holdings, UnitHoldings, SerialRegister, AssignmentRegister, Maintenance, Inspection,
        Defects, Discrepancy, ApprovalHistory, AuditTrail, SecurityEvents, WeeklyReturn,
    ];

    /// <summary>Reports over the audit trail need the audit permission installation-wide as well.</summary>
    public static bool IsAuditReport(string code) => code is AuditTrail or SecurityEvents;
}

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

public sealed record ItemTypeInfo(Guid Id, string CategoryName, string ItemCode, string Nomenclature, bool IsSerialized, bool IsLotTracked);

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

    Task<IReadOnlyList<InspectionSchedule>> GetSchedulesAsync(IReadOnlyCollection<Guid> unitIds, CancellationToken cancellationToken);

    Task<IReadOnlyList<Defect>> GetDefectsAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken);

    Task<IReadOnlyList<MaintenanceCase>> GetCasesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<Discrepancy>> GetDiscrepanciesAsync(IReadOnlyCollection<Guid> unitIds, CancellationToken cancellationToken);

    Task<IReadOnlyList<Verification>> GetVerificationsAsync(IReadOnlyCollection<Guid> unitIds, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken);

    Task<IReadOnlyList<(ApprovalRequest Request, IReadOnlyList<ApprovalRequestStep> Steps)>> GetApprovalHistoryAsync(
        IReadOnlyCollection<Guid> unitIds, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken);

    Task<IReadOnlyList<AuditEntry>> GetAuditEntriesAsync(DateTime fromUtc, DateTime toUtc, long maxEntryId, CancellationToken cancellationToken);

    Task<IReadOnlyList<SecurityEvent>> GetSecurityEventsAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken);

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
