namespace Inventory.Desktop.Api;

// W2 daily duty issue and return (mirror of the API's JSON).
public sealed record DutyIndentLineInput(Guid ItemTypeId, Guid PersonId, int Quantity, string? ActivityDescription = null);

public sealed record SaveDutyIndent(
    Guid UnitId, string ActivityTypeCode, string DutyReference, DateTime ExpectedIssueAt, DateTime? ExpectedReturnAt, string? Remarks, IReadOnlyList<DutyIndentLineInput> Lines);

public sealed record DutyIndentSaved(Guid IndentId, string IndentNumber, IReadOnlyList<string> Warnings);

public sealed record DutyIndentSubmitted(Guid? ApprovalRequestId);

public sealed record DutyIndentListItem(
    Guid Id, string IndentNumber, Guid UnitId, string UnitName, string ActivityTypeCode, string DutyReference, DateTime ExpectedIssueAt, DateTime? ExpectedReturnAt,
    string StatusCode, string? RaisedByName, DateTime CreatedAt, DateTime? SubmittedAt, string? WaitingForRoleCode, string? LastReason, int LineCount, int IssuedLines, int OutstandingLines,
    bool IsDirect = false);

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

/// <summary>The Company NCO's routine issue; the stock moves at once.</summary>
public sealed record DirectDutyIssue(Guid UnitId, Guid PersonId, Guid ItemTypeId, Guid StoreId, Guid? SerializedItemId = null, Guid? LotId = null, int Quantity = 1);

public sealed record DirectDutyIssued(Guid IssueLineId, string IndentNumber);

public sealed record DirectDutyReturn(Guid IssueLineId, string? ReturnedSerialNumber, int? Quantity, string ConditionCode, string? ConditionRemarks);

public sealed record DutyAvailableSerial(Guid SerializedItemId, string SerialNumber, Guid StoreId, string StoreName);

public sealed record DutyScannedWeapon(
    Guid SerializedItemId, string AssetId, Guid ItemTypeId, string Nomenclature, string CategoryName, string SerialNumber,
    string StoreName, string PresenceCode, string ServiceabilityCode, bool Assigned);

public sealed record DutyAvailableLot(Guid LotId, string LotNumber, int Quantity, Guid StoreId, string StoreName);

public sealed record DutyAvailable(IReadOnlyList<DutyAvailableSerial> Serials, IReadOnlyList<DutyAvailableLot> Lots);

public sealed record PrepareDutyIssueLine(Guid IndentLineId, Guid? SerializedItemId, Guid? LotId, int Quantity = 1);

public sealed record PrepareDutyIssue(Guid IndentId, Guid StoreId, IReadOnlyList<PrepareDutyIssueLine> Lines);

public sealed record DutyIssuePrepared(IReadOnlyList<Guid> IssueLineIds);

public sealed record VerifyDutyLineRequest(bool Approve, string? ScannedSerialNumber = null, string? Remarks = null);

public sealed record AcknowledgeDutyRequest(string? Remarks = null);

public sealed record PrepareDutyReturn(Guid IssueLineId, string? ReturnedSerialNumber, int? Quantity, string ConditionCode, string? ConditionRemarks);

public sealed record DutyReturnOutcome(bool Accepted, string? RefusalCode, string? Message);

public sealed record RecordDutyHandover(Guid IssueLineId, Guid ToPersonId, string Reason, DateTime? HandoverAt = null);

public sealed record DutyDefectRequest(string Description, Guid? DefectTypeValueId = null);

public sealed record DutyHandoverView(
    Guid Id, Guid IssueLineId, string IndentNumber, string? SerialNumber, string ItemName, string FromPersonName, string ToPersonName, DateTime HandoverAt, string Reason,
    string? RecordedByName, DateTime RecordedAt, string? VerifiedByName, DateTime? VerifiedAt);

public sealed record DutyDispositionInput(Guid IssueLineId, string DispositionCode, string? Reason);

public sealed record CloseDutyDay(Guid UnitId, DateOnly DutyDate, IReadOnlyList<DutyDispositionInput> Dispositions, string? Remarks = null);

public sealed record DutyDayCloseLine(DutyIssueLineView Line, string? ProposedDisposition, string? BlockingReason, bool NeedsReason, bool TrainingContinuing);

public sealed record DutyDayCloseSheet(
    Guid UnitId, string UnitName, DateOnly DutyDate, bool CutoffConfigured, bool AlreadyClosed, int ApprovedIndents, int IssuedLines, int ReturnedLines, int PendingAcknowledgements,
    int OutstandingLines, int DamagedReturns, int OpenDiscrepancies, int CancelledLines, int LinesNeedingReason, int BlockedLines, IReadOnlyList<DutyDayCloseLine> Lines);

public sealed record DutyDayCloseView(
    Guid Id, Guid UnitId, string UnitName, DateOnly DutyDate, string? ClosedByName, DateTime ClosedAt, int TotalIssueLines, int ReturnedLines, int OutstandingLines,
    int HandoverLines, int DamagedLines, int ExceptionCount, string? Summary);

public sealed record DutyIdResponse(Guid Id);

public sealed record DutyEscalationResult(bool Configured, int Overdue, int NotifiedJco, int NotifiedCommander, int NotifiedQuartermaster);
