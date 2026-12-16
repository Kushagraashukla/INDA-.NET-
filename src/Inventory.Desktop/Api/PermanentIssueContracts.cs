namespace Inventory.Desktop.Api;

// W1 permanent issue, HAV portal, issue desk and Ammunition Custodian portal (mirror of the API's JSON).
public sealed record CreatePermanentIssue(Guid UnitId, Guid PersonId, Guid ItemTypeId, string Purpose, string EntitlementBasis, DateOnly? RequiredBy = null, string? Remarks = null);

public sealed record PermanentIssueCreated(Guid DemandId, Guid PermanentIssueId, string DemandNumber, bool IdenticalItemHeld);

public sealed record HandoverStepRequest(string? Remarks = null);

public sealed record ReserveSerialRequest(Guid SerializedItemId);

public sealed record ServiceabilityRequest(bool Serviceable, string? Remarks = null, string? DefectDescription = null);

public sealed record PermanentIssueListItem(
    Guid DemandId, Guid PermanentIssueId, string DemandNumber, Guid UnitId, string UnitName, Guid PersonId, string PersonName, string PersonnelNumber,
    Guid ItemTypeId, string ItemCode, string ItemName, string StageCode, string DemandStatusCode, bool IsUrgent, DateTime? UrgentDueAt, bool UrgentOverdue,
    bool IdenticalItemHeld, DateTime CreatedAt, DateTime? SubmittedAt, Guid MakerUserId, string? MakerName, string? WaitingForRoleCode, bool NoDelegateFlag,
    string? LastReason, Guid? HandoverId, string? HandoverStatusCode, string? OrderNumber);

public sealed record IssueStageView(int StepNo, string StepActionCode, string? RequiredRoleCode, string? DecisionCode, string? DecidedByName, DateTime? DecidedAt, string? Remarks);

public sealed record IssueEventView(string EventCode, string? StageCode, string? ActorName, DateTime OccurredAt, string? Remarks);

public sealed record ReservableSerial(Guid SerializedItemId, string SerialNumber, Guid StoreId, string StoreName);

public sealed record SoldierListItem(Guid PersonId, string PersonnelNumber, string FullName, string? RankName, Guid UnitId, string UnitName, int ItemsOnCharge);

public sealed record EntitlementPosition(string StatusCode, Guid? AuthorisedUnitId, int? Authorised, int Held, string? AuthorityReference);

public sealed record ReservationView(Guid Id, Guid SerializedItemId, string SerialNumber, string StateCode, string? ReservedByName, DateTime ReservedAt, DateTime? ReleasedAt, string? ReleaseReason);

public sealed record IssueOrderView(Guid Id, string? OrderNumber, string StatusCode, DateTime PreparedAt, string? ApprovedByName, DateTime? ApprovedAt, DateTime? ValidUntil, bool ValidityConfigured);

public sealed record HandoverView(
    Guid Id, string VoucherNumber, Guid DocumentId, string? DocumentNumber, Guid AssignmentId, Guid SerializedItemId, string SerialNumber, string StatusCode,
    string? PreparedByName, DateTime PreparedAt, string? ArmourerName, DateTime? ArmourerAt, string? ArmourerRemarks, string? VerifiedByName, DateTime? VerifiedAt,
    string? VerifiedRemarks, string? AcknowledgedPersonName, string? AcknowledgementRecordedByName, DateTime? AcknowledgedAt, string? WitnessName, DateTime? WitnessedAt,
    DateTime? IssuedAt, string? AccountedByName, DateTime? AccountedAt, string? AccountReference, string? CancelReason);

public sealed record PermanentIssueDetail(
    PermanentIssueListItem Item, string Purpose, string EntitlementBasis, DateOnly? RequiredBy, string? Remarks, EntitlementPosition Entitlement,
    int HeldOfSameType, IReadOnlyList<IssueStageView> Stages, IReadOnlyList<IssueEventView> Events, ReservationView? Reservation, IssueOrderView? Order,
    HandoverView? Handover, IReadOnlyList<string> NextActions);

public sealed record DelegationListItem(
    Guid Id, Guid AbsentUserId, string AbsentName, Guid? DelegateUserId, string? DelegateName, Guid ScopeUnitId, DateOnly FromDate, DateOnly ToDate,
    string? Remarks, DateTime? CancelledAt);

public sealed record ApproverCandidate(Guid UserId, string DisplayName, string Username, IReadOnlyList<string> RoleCodes)
{
    public string Label => $"{DisplayName} ({string.Join(", ", RoleCodes)})";
}

public sealed record CreateDelegation(Guid AbsentUserId, Guid? DelegateUserId, Guid ScopeUnitId, DateOnly FromDate, DateOnly ToDate, string? Remarks = null);

public sealed record HavUnit(Guid UnitId, string UnitCode, string UnitName, int Soldiers);

public sealed record HavDashboard(IReadOnlyList<HavUnit> Units, int Open, int ReturnedToHav, int AwaitingWitness, int PendingReturn, int Urgent, IReadOnlyList<PermanentIssueListItem> Recent);

public sealed record IssueDeskItem(PermanentIssueListItem Item, string ActionCode);

public sealed record IssueDesk(IReadOnlyList<IssueDeskItem> Items, IReadOnlyList<PermanentIssueListItem> NoDelegateFlagged);

public sealed record AmmunitionStockLine(Guid ItemTypeId, string ItemCode, string Nomenclature, Guid? LotId, string? LotNumber, DateOnly? ExpiryDate, string StoreName, int Quantity);

public sealed record AmmunitionDocumentLine(Guid DocumentId, string DocumentNumber, string KindCode, string StatusCode, DateTime EffectiveAt, string ItemCode, string? LotNumber, int Quantity, string? Reference);

public sealed record AmmunitionPending(string Kind, string Reference, string Detail, DateTime Since);

public sealed record AmmunitionPortal(Guid UnitId, string UnitName, IReadOnlyList<AmmunitionStockLine> Stock, IReadOnlyList<AmmunitionDocumentLine> Documents, IReadOnlyList<AmmunitionPending> Pending, IReadOnlyList<string> ReportCodes);
