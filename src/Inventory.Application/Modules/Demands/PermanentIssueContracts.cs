using Inventory.Domain.Modules.Demands;

namespace Inventory.Application.Modules.Demands;

/// <summary>Raises a permanent-issue demand for one named soldier and one serialized item type (W1 step 1).</summary>
public sealed record CreatePermanentIssue(Guid UnitId, Guid PersonId, Guid ItemTypeId, string Purpose, string EntitlementBasis, DateOnly? RequiredBy = null, string? Remarks = null);

public sealed record UpdatePermanentIssue(string Purpose, string EntitlementBasis, DateOnly? RequiredBy = null, string? Remarks = null);

public sealed record PermanentIssueCreated(Guid DemandId, Guid PermanentIssueId, string DemandNumber, bool IdenticalItemHeld);

public sealed record ReserveSerialRequest(Guid SerializedItemId);

public sealed record CreateDelegation(Guid AbsentUserId, Guid? DelegateUserId, Guid ScopeUnitId, DateOnly FromDate, DateOnly ToDate, string? Remarks = null);

public sealed record HandoverStepRequest(string? Remarks = null);

public sealed record ServiceabilityRequest(bool Serviceable, string? Remarks = null, string? DefectDescription = null);

public sealed record AcknowledgeHandoverRequest(string? Remarks = null);

/// <summary>Entitlement of a unit for an item type against its authorised holding (W1 step 5): <c>WITHIN</c>, <c>EXCEEDED</c> or <c>NO_AUTHORISATION</c>.</summary>
public sealed record EntitlementPosition(string StatusCode, Guid? AuthorisedUnitId, int? Authorised, int Held, string? AuthorityReference);

public static class EntitlementStatuses
{
    public const string Within = "WITHIN";
    public const string Exceeded = "EXCEEDED";
    public const string NoAuthorisation = "NO_AUTHORISATION";
}

public sealed record PermanentIssueListItem(
    Guid DemandId, Guid PermanentIssueId, string DemandNumber, Guid UnitId, string UnitName, Guid PersonId, string PersonName, string PersonnelNumber,
    Guid ItemTypeId, string ItemCode, string ItemName, string StageCode, string DemandStatusCode, bool IsUrgent, DateTime? UrgentDueAt, bool UrgentOverdue,
    bool IdenticalItemHeld, DateTime CreatedAt, DateTime? SubmittedAt, Guid MakerUserId, string? MakerName, string? WaitingForRoleCode, bool NoDelegateFlag,
    string? LastReason, Guid? HandoverId, string? HandoverStatusCode, string? OrderNumber);

public sealed record IssueStageView(int StepNo, string StepActionCode, string? RequiredRoleCode, string? DecisionCode, string? DecidedByName, DateTime? DecidedAt, string? Remarks);

public sealed record IssueEventView(string EventCode, string? StageCode, string? ActorName, DateTime OccurredAt, string? Remarks);

public sealed record ReservationView(Guid Id, Guid SerializedItemId, string SerialNumber, string StateCode, string? ReservedByName, DateTime ReservedAt, DateTime? ReleasedAt, string? ReleaseReason);

public sealed record IssueOrderView(Guid Id, string? OrderNumber, string StatusCode, DateTime PreparedAt, string? ApprovedByName, DateTime? ApprovedAt, DateTime? ValidUntil, bool ValidityConfigured);

public sealed record HandoverView(
    Guid Id, string VoucherNumber, Guid DocumentId, string? DocumentNumber, Guid AssignmentId, Guid SerializedItemId, string SerialNumber, string StatusCode,
    string? PreparedByName, DateTime PreparedAt, string? ArmourerName, DateTime? ArmourerAt, string? ArmourerRemarks, string? VerifiedByName, DateTime? VerifiedAt,
    string? VerifiedRemarks, string? AcknowledgedPersonName, string? AcknowledgementRecordedByName, DateTime? AcknowledgedAt, string? WitnessName, DateTime? WitnessedAt,
    DateTime? IssuedAt, string? AccountedByName, DateTime? AccountedAt, string? AccountReference, string? CancelReason);

public sealed record PermanentIssueDetail(
    PermanentIssueListItem Item, string Purpose, string EntitlementBasis, DateOnly? RequiredBy, string? Remarks, EntitlementPosition Entitlement,
    int HeldOfSameType, IReadOnlyList<IssueStageView> Stages, IReadOnlyList<IssueEventView> Events, ReservationView? Reservation,
    IssueOrderView? Order, HandoverView? Handover, IReadOnlyList<string> NextActions);

/// <summary>A serial that may be reserved: in a store, on charge, serviceable and not reserved.</summary>
public sealed record ReservableSerial(Guid SerializedItemId, string SerialNumber, Guid StoreId, string StoreName);

public sealed record SoldierListItem(Guid PersonId, string PersonnelNumber, string FullName, string? RankName, Guid UnitId, string UnitName, int ItemsOnCharge);

public sealed record DelegationListItem(
    Guid Id, Guid AbsentUserId, string AbsentName, Guid? DelegateUserId, string? DelegateName, Guid ScopeUnitId, DateOnly FromDate, DateOnly ToDate,
    string? Remarks, DateTime? CancelledAt);

/// <summary>A user who may decide approval steps in a unit: the choices of the leave roster (absent approver, delegate).</summary>
public sealed record ApproverCandidate(Guid UserId, string DisplayName, string Username, IReadOnlyList<string> RoleCodes);

public sealed record HavDashboard(
    IReadOnlyList<HavUnit> Units, int Open, int ReturnedToHav, int AwaitingWitness, int PendingReturn, int Urgent, IReadOnlyList<PermanentIssueListItem> Recent);

public sealed record HavUnit(Guid UnitId, string UnitCode, string UnitName, int Soldiers);

public sealed record IssueDeskItem(PermanentIssueListItem Item, string ActionCode);

public sealed record IssueDesk(IReadOnlyList<IssueDeskItem> Items, IReadOnlyList<PermanentIssueListItem> NoDelegateFlagged);

public sealed record AmmunitionStockLine(Guid ItemTypeId, string ItemCode, string Nomenclature, Guid? LotId, string? LotNumber, DateOnly? ExpiryDate, string StoreName, int Quantity);

public sealed record AmmunitionDocumentLine(Guid DocumentId, string DocumentNumber, string KindCode, string StatusCode, DateTime EffectiveAt, string ItemCode, string? LotNumber, int Quantity, string? Reference);

public sealed record AmmunitionPending(string Kind, string Reference, string Detail, DateTime Since);

public sealed record AmmunitionPortal(
    Guid UnitId, string UnitName, IReadOnlyList<AmmunitionStockLine> Stock, IReadOnlyList<AmmunitionDocumentLine> Documents, IReadOnlyList<AmmunitionPending> Pending,
    IReadOnlyList<string> ReportCodes);

public static class IssueActions
{
    public const string Reserve = "RESERVE";
    public const string PrepareVoucher = "PREPARE_VOUCHER";
    public const string ConfirmServiceability = "CONFIRM_SERVICEABILITY";
    public const string Verify = "VERIFY";
    public const string Acknowledge = "ACKNOWLEDGE";
    public const string Witness = "WITNESS";
    public const string Account = "ACCOUNT";
    public const string Decide = "DECIDE";
    public const string Mark = "MARK_URGENT";
    public const string Correct = "CORRECT";
}

/// <summary>Persistence port of W1 (permanent issue). <c>Find…</c> methods return tracked entities; <c>Get…</c> and views are read-only.</summary>
public interface IPermanentIssueData
{
    Task<PermanentIssue?> FindAsync(Guid id, CancellationToken cancellationToken);

    Task<PermanentIssue?> FindByDemandAsync(Guid demandId, CancellationToken cancellationToken);

    Task<IssueReservation?> FindActiveReservationAsync(Guid demandId, CancellationToken cancellationToken);

    Task<bool> IsSerialReservedAsync(Guid serializedItemId, CancellationToken cancellationToken);

    /// <summary>The order still open for the demand (DRAFT or ACTIVE), tracked.</summary>
    Task<IssueOrder?> FindOpenOrderAsync(Guid demandId, CancellationToken cancellationToken);

    Task<IssueOrder?> FindOrderAsync(Guid id, CancellationToken cancellationToken);

    Task<IssueHandover?> FindHandoverAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The handover of the demand that is not cancelled, tracked.</summary>
    Task<IssueHandover?> FindLiveHandoverAsync(Guid demandId, CancellationToken cancellationToken);

    Task<IssueHandover?> FindHandoverByDocumentAsync(Guid documentId, CancellationToken cancellationToken);

    Task<IReadOnlyList<IssueOrder>> GetDueOrdersAsync(DateTime now, CancellationToken cancellationToken);

    Task<ApproverDelegation?> FindDelegationAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Quantity of the item type the person has on charge now.</summary>
    Task<int> CountHeldByPersonAsync(Guid personId, Guid itemTypeId, CancellationToken cancellationToken);

    Task<EntitlementPosition> GetEntitlementAsync(Guid unitId, Guid itemTypeId, DateOnly date, CancellationToken cancellationToken);

    /// <summary>The unit and store of the free (in store, unassigned) holding of the serial, or null when it is not free.</summary>
    Task<(Guid StoreId, Guid OwnerUnitId)?> FindFreeHoldingAsync(Guid serializedItemId, CancellationToken cancellationToken);

    /// <summary>Whether the user holds the permission through a grant covering the unit (used to vet a delegate).</summary>
    Task<bool> UserHoldsPermissionAsync(Guid userId, string permissionCode, Guid unitId, DateOnly date, CancellationToken cancellationToken);

    /// <summary>Active users holding the role through a grant covering the unit.</summary>
    Task<IReadOnlyList<Guid>> GetRoleHolderUserIdsAsync(string roleCode, Guid unitId, DateOnly date, CancellationToken cancellationToken);

    /// <summary>The unit's person-linked user who is the soldier's own account, if any.</summary>
    Task<IReadOnlyList<PermanentIssueListItem>> ListAsync(IReadOnlyCollection<Guid> unitIds, string? stageCode, Guid? personId, Guid? makerUserId, int skip, int take, CancellationToken cancellationToken);

    Task<PermanentIssueDetail?> DetailAsync(Guid demandId, CancellationToken cancellationToken);

    /// <summary>The approval request of the demand while it is pending, else null.</summary>
    Task<Guid?> FindRequestIdAsync(Guid demandId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ReservableSerial>> GetReservableSerialsAsync(Guid itemTypeId, CancellationToken cancellationToken);

    Task<IReadOnlyList<SoldierListItem>> GetSoldiersAsync(IReadOnlyCollection<Guid> unitIds, string? search, int take, CancellationToken cancellationToken);

    /// <summary>Active users holding <c>apr.decide</c> through a grant covering the unit, with their role codes.</summary>
    Task<IReadOnlyList<ApproverCandidate>> GetApproverCandidatesAsync(Guid unitId, DateOnly date, CancellationToken cancellationToken);

    Task<IReadOnlyList<DelegationListItem>> GetDelegationsAsync(IReadOnlyCollection<Guid> unitIds, CancellationToken cancellationToken);

    /// <summary>Stages with items waiting for a role; used by the desk and the flag for requests that nobody can decide.</summary>
    Task<IReadOnlyList<PermanentIssueListItem>> GetOpenAsync(IReadOnlyCollection<Guid> unitIds, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> GetDescendantUnitIdsAsync(Guid unitId, CancellationToken cancellationToken);

    Task<(Guid UnitId, string UnitCode, string UnitName)?> FindUnitSummaryAsync(Guid unitId, CancellationToken cancellationToken);

    Task<IReadOnlyList<AmmunitionStockLine>> GetAmmunitionStockAsync(IReadOnlyCollection<Guid> unitIds, CancellationToken cancellationToken);

    Task<IReadOnlyList<AmmunitionDocumentLine>> GetAmmunitionDocumentsAsync(IReadOnlyCollection<Guid> unitIds, int take, CancellationToken cancellationToken);

    Task<IReadOnlyList<AmmunitionPending>> GetAmmunitionPendingAsync(IReadOnlyCollection<Guid> unitIds, CancellationToken cancellationToken);

    void Add(object entity);
}
