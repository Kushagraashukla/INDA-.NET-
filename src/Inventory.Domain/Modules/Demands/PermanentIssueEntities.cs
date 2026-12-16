namespace Inventory.Domain.Modules.Demands;

/// <summary>
/// W1 (Permanent Issue) data of a demand for one named soldier and one serialized item type (table <c>dmd_permanent_issue</c>).
/// The demand itself is an ordinary <see cref="Demand"/>; this row adds the soldier, the entitlement basis, the W1 stage and the
/// urgent lane. Its approval chain is the <c>DMD.PERMANENT_ISSUE</c> rule; the stages after the order (voucher, serviceability,
/// physical verification, acknowledgement, accounting) are recorded on <see cref="IssueHandover"/>.
/// </summary>
public sealed class PermanentIssue
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid DemandId { get; set; }

    /// <summary>The named soldier.</summary>
    public Guid PersonId { get; set; }

    public Guid ItemTypeId { get; set; }

    /// <summary>Why the soldier is entitled to the item (free text of the raising Havildar).</summary>
    public required string EntitlementBasis { get; set; }

    public string StageCode { get; set; } = PermanentIssueStages.Draft;

    /// <summary>The soldier already holds an item of this type on charge: the Company Commander must record a remark.</summary>
    public bool IdenticalItemHeld { get; set; }

    public bool IsUrgent { get; set; }

    public Guid? UrgentMarkedByUserId { get; set; }

    public DateTime? UrgentMarkedAt { get; set; }

    /// <summary>When the urgent request should have been decided; null when no timer length is configured.</summary>
    public DateTime? UrgentDueAt { get; set; }

    public DateTime CreatedAt { get; set; }

    public long RowVersion { get; set; } = 1;
}

/// <summary>W1 stage codes (<c>dmd_permanent_issue.stage_code</c>). The names follow the approved workflow.</summary>
public static class PermanentIssueStages
{
    public const string Draft = "DRAFT";
    public const string Raised = "RAISED";
    public const string VerifiedCompany = "VERIFIED-COY";
    public const string CompanyApproved = "COY-APPROVED";
    public const string Reserved = "RESERVED";
    public const string QmCleared = "QM-CLEARED";
    public const string SmVerified = "SM-VERIFIED";
    public const string SecondInCommandReviewed = "2IC-REVIEWED";
    public const string CoApproved = "CO-APPROVED";
    public const string VoucherDraft = "ISV-DRAFT";
    public const string ArmourerConfirmed = "ARMOURER-CONFIRMED";
    public const string Verified = "VERIFIED";
    public const string Acknowledged = "ACKNOWLEDGED";
    public const string Issued = "ISSUED";
    public const string Accounted = "PENDING-RETURN";
    public const string Closed = "CLOSED";
    public const string Returned = "RETURNED-TO-HAV";
    public const string Cancelled = "CANCELLED";
    public const string Expired = "EXPIRED";

    public static IReadOnlyList<string> All { get; } =
    [
        Draft, Raised, VerifiedCompany, CompanyApproved, Reserved, QmCleared, SmVerified, SecondInCommandReviewed, CoApproved,
        VoucherDraft, ArmourerConfirmed, Verified, Acknowledged, Issued, Accounted, Closed, Returned, Cancelled, Expired,
    ];
}

/// <summary>
/// A serial held back for one demand (table <c>dmd_issue_reservation</c>). A serial can have only one ACTIVE reservation and a
/// demand only one (partial unique indexes), so a reserved serial cannot be allocated to another demand.
/// </summary>
public sealed class IssueReservation
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid DemandId { get; set; }

    public Guid SerializedItemId { get; set; }

    public Guid ReservedByUserId { get; set; }

    public DateTime ReservedAt { get; set; }

    public string StateCode { get; set; } = ReservationStates.Active;

    public DateTime? ReleasedAt { get; set; }

    public Guid? ReleasedByUserId { get; set; }

    public string? ReleaseReason { get; set; }

    public long RowVersion { get; set; } = 1;
}

public static class ReservationStates
{
    public const string Active = "ACTIVE";
    public const string Consumed = "CONSUMED";
    public const string Released = "RELEASED";

    public static IReadOnlyList<string> All { get; } = [Active, Consumed, Released];
}

/// <summary>
/// The Issue Order (table <c>dmd_issue_order</c>). The Subedar Major prepares the draft; the Commanding Officer's approval
/// gives it its number <c>IO-yyyy-nnnn</c>. It is valid until <see cref="ValidUntil"/> when the validity setting is configured;
/// an expired order releases the reservation.
/// </summary>
public sealed class IssueOrder
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Null while the order is a draft.</summary>
    public string? OrderNumber { get; set; }

    public Guid DemandId { get; set; }

    public string StatusCode { get; set; } = IssueOrderStatuses.Draft;

    public Guid PreparedByUserId { get; set; }

    public DateTime PreparedAt { get; set; }

    public Guid? ApprovedByUserId { get; set; }

    public DateTime? ApprovedAt { get; set; }

    /// <summary>Null when the validity period is not configured (the order then does not expire and is flagged).</summary>
    public DateTime? ValidUntil { get; set; }

    public long RowVersion { get; set; } = 1;
}

public static class IssueOrderStatuses
{
    public const string Draft = "DRAFT";
    public const string Active = "ACTIVE";
    public const string Fulfilled = "FULFILLED";
    public const string Expired = "EXPIRED";
    public const string Cancelled = "CANCELLED";

    public static IReadOnlyList<string> All { get; } = [Draft, Active, Fulfilled, Expired, Cancelled];
}

/// <summary>
/// Issue voucher and handover record of one order (table <c>dmd_issue_handover</c>): the voucher is the ISSUE document of an
/// assignment, kept as a draft until the item is verified and acknowledged. Each stage names who did it and when, so the person
/// who prepared, the armourer, the verifying JCO, the recorder of the soldier's acknowledgement, the witness and the quartermaster
/// are all recorded independently.
/// </summary>
public sealed class IssueHandover
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid DemandId { get; set; }

    public Guid OrderId { get; set; }

    /// <summary><c>ISV-yyyy-nnnn</c>.</summary>
    public required string VoucherNumber { get; set; }

    public Guid DocumentId { get; set; }

    public Guid AssignmentId { get; set; }

    public Guid SerializedItemId { get; set; }

    public string StatusCode { get; set; } = HandoverStatuses.VoucherDraft;

    public Guid PreparedByUserId { get; set; }

    public DateTime PreparedAt { get; set; }

    public Guid? ArmourerUserId { get; set; }

    public DateTime? ArmourerAt { get; set; }

    public string? ArmourerRemarks { get; set; }

    public Guid? VerifiedByUserId { get; set; }

    public DateTime? VerifiedAt { get; set; }

    public string? VerifiedRemarks { get; set; }

    /// <summary>The soldier who acknowledged custody.</summary>
    public Guid? AcknowledgedPersonId { get; set; }

    /// <summary>The user who recorded the soldier's acknowledgement at the counter.</summary>
    public Guid? AcknowledgementRecordedByUserId { get; set; }

    public DateTime? AcknowledgedAt { get; set; }

    public Guid? WitnessUserId { get; set; }

    public DateTime? WitnessedAt { get; set; }

    public string? WitnessRemarks { get; set; }

    public DateTime? IssuedAt { get; set; }

    public Guid? AccountedByUserId { get; set; }

    public DateTime? AccountedAt { get; set; }

    /// <summary>Voucher reference of the account entry (the issue document number).</summary>
    public string? AccountReference { get; set; }

    public string? CancelReason { get; set; }

    public long RowVersion { get; set; } = 1;
}

public static class HandoverStatuses
{
    public const string VoucherDraft = "ISV-DRAFT";
    public const string ArmourerConfirmed = "ARMOURER-CONFIRMED";
    public const string Verified = "VERIFIED";
    public const string Acknowledged = "ACKNOWLEDGED";
    public const string Issued = "ISSUED";
    public const string Accounted = "ACCOUNTED";
    public const string Cancelled = "CANCELLED";

    public static IReadOnlyList<string> All { get; } = [VoucherDraft, ArmourerConfirmed, Verified, Acknowledged, Issued, Accounted, Cancelled];
}

/// <summary>
/// Append-only history of a permanent issue (table <c>dmd_issue_event</c>): every stage change, reservation, order, voucher,
/// verification, acknowledgement and flag with the actor, time and reason.
/// </summary>
public sealed class IssueEvent
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid DemandId { get; set; }

    public required string EventCode { get; set; }

    /// <summary>The stage after the event.</summary>
    public string? StageCode { get; set; }

    public Guid ActorUserId { get; set; }

    public DateTime OccurredAt { get; set; }

    public string? Remarks { get; set; }
}

/// <summary>
/// Leave roster entry kept by the Adjutant (table <c>dmd_delegation</c>): an approver is absent for a period and a named
/// delegate may decide the approval steps the absent person could decide inside the scope unit. With no delegate, the
/// requests waiting for the absent person are flagged.
/// </summary>
public sealed class ApproverDelegation
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid AbsentUserId { get; set; }

    /// <summary>Null = the approver is on leave and has no delegate.</summary>
    public Guid? DelegateUserId { get; set; }

    public Guid ScopeUnitId { get; set; }

    public DateOnly FromDate { get; set; }

    public DateOnly ToDate { get; set; }

    public string? Remarks { get; set; }

    public Guid CreatedByUserId { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? CancelledAt { get; set; }

    public Guid? CancelledByUserId { get; set; }

    public long RowVersion { get; set; } = 1;
}
