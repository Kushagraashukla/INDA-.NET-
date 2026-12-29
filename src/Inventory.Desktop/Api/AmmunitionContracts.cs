namespace Inventory.Desktop.Api;

// Ammunition Accounts (mirror of the API's JSON). No rule lives here: the API enforces every one of them.
public sealed record AmmDocumentInput(string Title, string Reference);

public sealed record AmmSubmitRequirement(
    Guid UnitId, Guid ItemTypeId, int Quantity, string Purpose, DateOnly ActivityDate, string AuthorityReference, Guid ReceivingAuthorityUserId, IReadOnlyList<AmmDocumentInput>? Documents);

public sealed record AmmIssueRounds(Guid RequirementId, Guid AccountId, int Quantity, string? Remarks, IReadOnlyList<AmmDocumentInput>? Documents);

public sealed record AmmPostActivity(Guid RequirementId, int Expended, int Returned, string? Remarks, IReadOnlyList<AmmDocumentInput>? Documents);

public sealed record AmmRecordReceipt(Guid AccountId, int Quantity, string AuthorityReference, string? Remarks, IReadOnlyList<AmmDocumentInput>? Documents);

public sealed record AmmRecordTransfer(Guid FromAccountId, Guid ToAccountId, int Quantity, string AuthorityReference, string? Remarks, IReadOnlyList<AmmDocumentInput>? Documents);

public sealed record AmmDeclareBalance(Guid AccountId, DateOnly PeriodFrom, DateOnly PeriodTo, int DeclaredBalance, string? Remarks, IReadOnlyList<AmmDocumentInput>? Documents);

public sealed record AmmTypeItem(Guid Id, string Code, string Name);

public sealed record AmmPerson(Guid UserId, string Username, string DisplayName);

public sealed record AmmRequirementItem(
    Guid Id, string Number, Guid UnitId, string UnitName, Guid ItemTypeId, string ItemName, int Quantity, string Purpose, DateOnly ActivityDate, string AuthorityReference,
    string StatusCode, string SubmittedByName, Guid SubmittedByUserId, string ReceivingAuthorityName, Guid ReceivingAuthorityUserId, Guid? AccountId, string? AccountNumber,
    int? IssuedQuantity, int? ExpendedQuantity, int? ReturnedQuantity, string? ReconciliationNumber, string? ReconciliationStatus, string? DecisionRemarks, DateTime SubmittedAt,
    string WaitingOn, string? MyRole = null, string? MyNext = null, bool CanActNow = false);

public sealed record AmmDocumentItem(Guid Id, string OwnerKind, string Title, string Reference, string AddedByName, DateTime AddedAt);

public sealed record AmmApprovalItem(string DecisionCode, string DecidedByName, DateTime DecidedAt, string? Remarks, string AuthorityReference, int SubmissionNo);

public sealed record AmmAcknowledgementItem(string AcknowledgedByName, DateTime AcknowledgedAt, int QuantityReceived, string? Remarks);

public sealed record AmmEntryItem(
    Guid Id, string EntryNumber, Guid AccountId, string AccountNumber, string KindCode, int Quantity, int Effect, string AuthorityReference, string? RequirementNumber,
    string? TransferReference, string? Remarks, string RecordedByName, DateTime RecordedAt, int RunningBalance);

public sealed record AmmEventItem(string ActionCode, string? FromStatus, string? ToStatus, string ActorName, DateTime At, string? Detail);

public sealed record AmmDiscrepancyRef(Guid Id, string Number, string StatusCode, int QuantityDifference);

public sealed record AmmRequirementDetail(
    AmmRequirementItem Item, IReadOnlyList<AmmDocumentItem> Documents, IReadOnlyList<AmmApprovalItem> Approvals, AmmAcknowledgementItem? Acknowledgement,
    IReadOnlyList<AmmEntryItem> Entries, IReadOnlyList<AmmEventItem> Events, AmmDiscrepancyRef? Discrepancy);

public sealed record AmmAccountItem(
    Guid Id, string AccountNumber, Guid UnitId, string UnitName, Guid ItemTypeId, string ItemName, string LotReference, int Balance, int OutstandingWithActivity, string? OpenReconciliationNumber);

public sealed record AmmReconciliationItem(
    Guid Id, string Number, Guid AccountId, string AccountNumber, string ItemName, Guid UnitId, string UnitName, DateOnly PeriodFrom, DateOnly PeriodTo, string StatusCode,
    string CustodianName, Guid CustodianUserId, int DeclaredBalance, DateTime DeclaredAt, string? QuartermasterName, int? BookBalance, int? UnaccountedRounds, int? BalanceDifference,
    DateTime? ComparedAt, string? CheckedByName, DateTime? CompletedAt, string? DiscrepancyNumber, string? DiscrepancyStatus, string? MyRole = null, string? MyNext = null, bool CanActNow = false);

public sealed record AmmAccountDetail(AmmAccountItem Account, IReadOnlyList<AmmEntryItem> Entries, IReadOnlyList<AmmReconciliationItem> Reconciliations);

public sealed record AmmReconciliationDetail(
    AmmReconciliationItem Item, string? DeclaredRemarks, string? ComparisonRemarks, int? CheckedBalance, string? CheckRemarks, IReadOnlyList<AmmDocumentItem> Documents,
    IReadOnlyList<AmmRequirementItem> Requirements, IReadOnlyList<AmmEventItem> Events, AmmDiscrepancyRef? Discrepancy);

public sealed record AmmOverview(int WaitingForMe, int OpenRequirements, int AccountsCount, int OpenDiscrepancies, int PendingReconciliations);

public sealed record AmmStatusResponse(string Status);

public sealed record AmmReferenceResponse(string Reference);
