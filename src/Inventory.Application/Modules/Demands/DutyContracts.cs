using Inventory.Domain.Modules.Demands;

namespace Inventory.Application.Modules.Demands;

// ---- commands ---------------------------------------------------------------------------------------------------------------

public sealed record DutyIndentLineInput(Guid ItemTypeId, Guid PersonId, int Quantity, string? ActivityDescription = null);

/// <summary>Creates or replaces the draft of a duty indent (W2 step 1).</summary>
public sealed record SaveDutyIndent(
    Guid UnitId, string ActivityTypeCode, string DutyReference, DateTime ExpectedIssueAt, DateTime? ExpectedReturnAt, string? Remarks,
    IReadOnlyList<DutyIndentLineInput> Lines);

/// <summary>The indent is saved; <see cref="Warnings"/> lists duplicate active requests for the same soldier and item (never blocking).</summary>
public sealed record DutyIndentSaved(Guid IndentId, string IndentNumber, IReadOnlyList<string> Warnings);

public sealed record DutyReasonRequest(string Reason);

/// <summary>One serial (or lot quantity) chosen against an approved indent line.</summary>
public sealed record PrepareDutyIssueLine(Guid IndentLineId, Guid? SerializedItemId, Guid? LotId, int Quantity = 1);

public sealed record PrepareDutyIssue(Guid IndentId, Guid StoreId, IReadOnlyList<PrepareDutyIssueLine> Lines);

public sealed record DutyIssuePrepared(IReadOnlyList<Guid> IssueLineIds);

/// <summary>The Kote JCO's counter-check: the serial read off the item must equal the prepared serial.</summary>
public sealed record VerifyDutyLineRequest(bool Approve, string? ScannedSerialNumber = null, string? Remarks = null);

public sealed record AcknowledgeDutyRequest(string? Remarks = null);

public sealed record PrepareDutyReturn(Guid IssueLineId, string? ReturnedSerialNumber, int? Quantity, string ConditionCode, string? ConditionRemarks);

/// <summary>Outcome of presenting a return: a wrong serial is refused (and recorded), never posted.</summary>
public sealed record DutyReturnOutcome(bool Accepted, string? RefusalCode, string? Message);

/// <summary>
/// The Company NCO's routine daily issue (<c>duty.direct</c>): one soldier of the company, one serial (or lot quantity) drawn from a store
/// the company can draw from. The stock moves at once; the Company JCO later approves the consolidated day sheet.
/// </summary>
public sealed record DirectDutyIssue(Guid UnitId, Guid PersonId, Guid ItemTypeId, Guid StoreId, Guid? SerializedItemId = null, Guid? LotId = null, int Quantity = 1);

public sealed record DirectDutyIssued(Guid IssueLineId, string IndentNumber);

/// <summary>The Company NCO's takeback: the serial read off the item is checked against the issued serial, then the return is posted at once.</summary>
public sealed record DirectDutyReturn(Guid IssueLineId, string? ReturnedSerialNumber, int? Quantity, string ConditionCode, string? ConditionRemarks);

public sealed record RecordDutyHandover(Guid IssueLineId, Guid ToPersonId, string Reason, DateTime? HandoverAt = null);

public sealed record ReportDutyDefect(Guid IssueLineId, string Description, Guid? DefectTypeValueId = null);

public sealed record DutyDispositionInput(Guid IssueLineId, string DispositionCode, string? Reason);

public sealed record CloseDutyDay(Guid UnitId, DateOnly DutyDate, IReadOnlyList<DutyDispositionInput> Dispositions, string? Remarks = null);

public sealed record DutyEscalationResult(bool Configured, int Overdue, int NotifiedJco, int NotifiedCommander, int NotifiedQuartermaster);

// ---- views ------------------------------------------------------------------------------------------------------------------

public sealed record DutyIndentListItem(
    Guid Id, string IndentNumber, Guid UnitId, string UnitName, string ActivityTypeCode, string DutyReference, DateTime ExpectedIssueAt, DateTime? ExpectedReturnAt,
    string StatusCode, string? RaisedByName, DateTime CreatedAt, DateTime? SubmittedAt, string? WaitingForRoleCode, string? LastReason, int LineCount, int IssuedLines, int OutstandingLines,
    bool IsDirect = false);

/// <summary>One W2 step that waits for the signed-in user (Home "pending work").</summary>
public sealed record DutyTaskRow(Guid SubjectId, string SubjectType, string Reference, string ActionCode, Guid UnitId, DateTime Since, string? Title);

public static class DutyTaskActions
{
    public const string PrepareIssue = "PREPARE_ISSUE";
    public const string VerifyIssue = "VERIFY_ISSUE";
    public const string VerifyReturn = "VERIFY_RETURN";
    public const string CloseDay = "CLOSE_DAY";
}

public sealed record DutyIndentLineView(
    Guid Id, int LineNo, Guid ItemTypeId, string ItemCode, string ItemName, bool IsSerialized, Guid PersonId, string PersonName, string PersonnelNumber,
    int RequestedQuantity, int? ApprovedQuantity, int IssuedQuantity, string? ActivityDescription, string StatusCode);

public sealed record DutyIssueLineView(
    Guid Id, Guid IndentId, string IndentNumber, string ActivityTypeCode, Guid IndentLineId, Guid UnitId, string UnitName, Guid PersonId, string PersonName,
    string PersonnelNumber, Guid ItemTypeId, string ItemName, Guid? SerializedItemId, string? SerialNumber, Guid? LotId, string? LotNumber, int Quantity, int ReturnedQuantity,
    string StatusCode, Guid IssueDocumentId, string? IssueDocumentNumber, string? PreparedByName, DateTime PreparedAt, string? VerifiedByName, DateTime? VerifiedAt,
    string? VerifyRemarks, DateTime? IssuedAt, string? AcknowledgedPersonName, DateTime? AcknowledgedAt, string? AcknowledgementRecordedByName, string? ReturnedByName,
    DateTime? ReturnedAt, string? ReturnVerifiedByName, DateTime? ReturnVerifiedAt, string? ReturnConditionCode, string? ConditionRemarks, Guid? DefectId, string? DefectNumber,
    string? DefectStatusCode, string? MismatchSerialNumber, DateTime? MismatchAt, int MismatchCount, string? DispositionCode, string? DispositionReason, string? DiscrepancyNumber,
    string? HandoverToName, bool IsOverdue, string? RejectReason, bool NeedsApproval, bool IsDirect = false);

public sealed record DutyIndentDetail(
    DutyIndentListItem Item, string? Remarks, string? AuthorityReference, string? DecisionReason, string? CancelReason, IReadOnlyList<DutyIndentLineView> Lines,
    IReadOnlyList<IssueStageView> Stages, IReadOnlyList<DutyIssueLineView> IssueLines, IReadOnlyList<string> NextActions);

/// <summary>A serial that may be drawn on duty: serviceable, in the store, unassigned, not reserved, not out and not awaiting maintenance.</summary>
public sealed record DutyAvailableSerial(Guid SerializedItemId, string SerialNumber, Guid StoreId, string StoreName);

/// <summary>A weapon found by its Asset ID (barcode) within a unit's duty scope. Facts only; nothing here authorises an issue or return.</summary>
public sealed record DutyScannedWeapon(
    Guid SerializedItemId, string AssetId, Guid ItemTypeId, string Nomenclature, string CategoryName, string SerialNumber,
    string StoreName, string PresenceCode, string ServiceabilityCode, bool Assigned);

public sealed record DutyAvailableLot(Guid LotId, string LotNumber, int Quantity, Guid StoreId, string StoreName);

public sealed record DutyHandoverView(
    Guid Id, Guid IssueLineId, string IndentNumber, string? SerialNumber, string ItemName, string FromPersonName, string ToPersonName, DateTime HandoverAt, string Reason,
    string? RecordedByName, DateTime RecordedAt, string? VerifiedByName, DateTime? VerifiedAt);

public sealed record DutyDayCloseLine(DutyIssueLineView Line, string? ProposedDisposition, string? BlockingReason, bool NeedsReason, bool TrainingContinuing);

public sealed record DutyDayCloseSheet(
    Guid UnitId, string UnitName, DateOnly DutyDate, bool CutoffConfigured, bool AlreadyClosed, int ApprovedIndents, int IssuedLines, int ReturnedLines, int PendingAcknowledgements,
    int OutstandingLines, int DamagedReturns, int OpenDiscrepancies, int CancelledLines, int LinesNeedingReason, int BlockedLines, IReadOnlyList<DutyDayCloseLine> Lines);

public sealed record DutyDayCloseView(
    Guid Id, Guid UnitId, string UnitName, DateOnly DutyDate, string? ClosedByName, DateTime ClosedAt, int TotalIssueLines, int ReturnedLines, int OutstandingLines,
    int HandoverLines, int DamagedLines, int ExceptionCount, string? Summary);

// ---- persistence port -------------------------------------------------------------------------------------------------------

public interface IDutyData
{
    void Add(object entity);

    Task<DutyIndent?> FindIndentAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<DutyIndentLine>> GetIndentLinesAsync(Guid indentId, CancellationToken cancellationToken);

    void RemoveIndentLines(IEnumerable<DutyIndentLine> lines);

    Task<DutyIndentLine?> FindIndentLineAsync(Guid id, CancellationToken cancellationToken);

    Task<DutyIssueLine?> FindIssueLineAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<DutyIssueLine>> GetIssueLinesAsync(Guid indentId, CancellationToken cancellationToken);

    /// <summary>The live (not rejected, cancelled or returned) issue line holding the serial, if any.</summary>
    Task<DutyIssueLine?> FindLiveIssueLineBySerialAsync(Guid serializedItemId, CancellationToken cancellationToken);

    Task<DutyIssueLine?> FindIssueLineByIssueDocumentAsync(Guid documentId, CancellationToken cancellationToken);

    Task<DutyIssueLine?> FindIssueLineByReturnDocumentAsync(Guid documentId, CancellationToken cancellationToken);

    Task<IReadOnlyList<DutyHandover>> GetHandoversAsync(Guid issueLineId, CancellationToken cancellationToken);

    Task<DutyHandover?> FindHandoverAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Other live indents of the unit that already ask the same item for the same soldier (duplicate warning).</summary>
    Task<IReadOnlyList<string>> FindDuplicateRequestsAsync(Guid personId, Guid itemTypeId, Guid? exceptIndentId, CancellationToken cancellationToken);

    Task<Guid?> FindLookupValueIdAsync(string listCode, string valueCode, CancellationToken cancellationToken);

    Task<IReadOnlyList<DutyIssueLine>> GetDayCloseCandidatesAsync(Guid unitId, CancellationToken cancellationToken);

    Task<DutyDayClose?> FindDayCloseAsync(Guid unitId, DateOnly date, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> GetRoleHolderUserIdsAsync(string roleCode, Guid unitId, DateOnly date, CancellationToken cancellationToken);

    Task<bool> NotificationExistsAsync(string dedupeKey, CancellationToken cancellationToken);

    Task<(Guid? PersonId, string? Name)> FindUserPersonAsync(Guid userId, CancellationToken cancellationToken);

    // ---- queries (read models) ----

    Task<IReadOnlyList<DutyIndentListItem>> ListIndentsAsync(Guid? unitId, string? statusCode, Guid? raisedByUserId, CancellationToken cancellationToken);

    Task<DutyIndentDetail?> GetIndentDetailAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<DutyIssueLineView>> ListIssueLinesAsync(Guid? unitId, IReadOnlyCollection<string>? statuses, Guid? indentId, CancellationToken cancellationToken);

    Task<DutyIssueLineView?> GetIssueLineViewAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<DutyAvailableSerial>> ListAvailableSerialsAsync(Guid unitId, Guid itemTypeId, CancellationToken cancellationToken);

    Task<DutyScannedWeapon?> FindScannedWeaponAsync(Guid unitId, string assetId, CancellationToken cancellationToken);

    Task<IReadOnlyList<DutyAvailableLot>> ListAvailableLotsAsync(Guid unitId, Guid itemTypeId, CancellationToken cancellationToken);

    Task<IReadOnlyList<DutyHandoverView>> ListHandoversAsync(Guid? unitId, Guid? issueLineId, CancellationToken cancellationToken);

    Task<IReadOnlyList<DutyDayCloseView>> ListDayClosesAsync(Guid? unitId, CancellationToken cancellationToken);

    Task<DutyDayCloseView?> GetDayCloseAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<DutyIssueLineView>> ListDayCloseLinesAsync(Guid dayCloseId, CancellationToken cancellationToken);

    Task<int> CountApprovedIndentsAsync(Guid unitId, CancellationToken cancellationToken);

    Task<int> CountOpenDutyDiscrepanciesAsync(Guid unitId, CancellationToken cancellationToken);
}
