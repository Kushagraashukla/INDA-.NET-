namespace Inventory.Domain.Modules.Demands;

/// <summary>
/// W2 (Daily Duty Issue and Return) indent header (table <c>dmd_duty_indent</c>): a company's requirement of items for named soldiers
/// for a duty, parade or training programme. Approval of an indent never moves stock; the stock moves only when the Kote JCO has
/// verified the prepared issue and the existing <c>DUTY_OUT</c> document is posted.
/// </summary>
public sealed class DutyIndent
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary><c>IND-yyyy-nnnn</c>.</summary>
    public required string IndentNumber { get; set; }

    /// <summary>The company raising the indent; unit isolation follows this unit.</summary>
    public Guid UnitId { get; set; }

    public string ActivityTypeCode { get; set; } = DutyActivityTypes.Duty;

    /// <summary>The duty roster, parade order or training programme the indent is based on.</summary>
    public required string DutyReference { get; set; }

    public DateTime ExpectedIssueAt { get; set; }

    /// <summary>Required for DUTY and PARADE; training custody duration is not defined (pending), so it stays optional there.</summary>
    public DateTime? ExpectedReturnAt { get; set; }

    public string StatusCode { get; set; } = DutyIndentStatuses.Draft;

    public Guid RaisedByUserId { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? SubmittedAt { get; set; }

    public Guid? ApprovalRequestId { get; set; }

    /// <summary>Standing-order or other authority the approver relied on (free text; no standing order is assumed).</summary>
    public string? AuthorityReference { get; set; }

    public Guid? DecisionByUserId { get; set; }

    public DateTime? DecisionAt { get; set; }

    /// <summary>Mandatory reason when the indent is returned or rejected.</summary>
    public string? DecisionReason { get; set; }

    public string? CancelReason { get; set; }

    public string? Remarks { get; set; }

    /// <summary>
    /// True for a routine daily issue recorded directly by the Company NCO (<c>duty.direct</c>): the indent is created already approved, for
    /// that one issue, and never goes through the Havildar / Commander / Kote chain. False for every ordinary indent.
    /// </summary>
    public bool IsDirect { get; set; }

    public long RowVersion { get; set; } = 1;
}

public static class DutyActivityTypes
{
    public const string Duty = "DUTY";
    public const string Parade = "PARADE";
    public const string Training = "TRAINING";

    public static IReadOnlyList<string> All { get; } = [Duty, Parade, Training];
}

public static class DutyIndentStatuses
{
    public const string Draft = "DRAFT";
    public const string Raised = "RAISED";
    public const string Approved = "APPROVED";
    public const string Returned = "RETURNED";
    public const string Rejected = "REJECTED";
    public const string Cancelled = "CANCELLED";
    public const string Completed = "COMPLETED";

    public static IReadOnlyList<string> All { get; } = [Draft, Raised, Approved, Returned, Rejected, Cancelled, Completed];
}

/// <summary>One requested item for one named soldier (table <c>dmd_duty_indent_line</c>).</summary>
public sealed class DutyIndentLine
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid IndentId { get; set; }

    public int LineNo { get; set; }

    public Guid ItemTypeId { get; set; }

    /// <summary>The named soldier who will draw the item.</summary>
    public Guid PersonId { get; set; }

    public int RequestedQuantity { get; set; }

    /// <summary>Set when the indent is approved (equal to the requested quantity; no partial approval is defined).</summary>
    public int? ApprovedQuantity { get; set; }

    /// <summary>What the soldier does with the item (post, patrol, drill ...).</summary>
    public string? ActivityDescription { get; set; }

    public string StatusCode { get; set; } = DutyIndentLineStatuses.Open;

    public long RowVersion { get; set; } = 1;
}

public static class DutyIndentLineStatuses
{
    public const string Open = "OPEN";
    public const string Fulfilled = "FULFILLED";
    public const string Cancelled = "CANCELLED";

    public static IReadOnlyList<string> All { get; } = [Open, Fulfilled, Cancelled];
}

/// <summary>
/// The actual custody of one issued serial or lot quantity against an indent line (table <c>dmd_duty_issue_line</c>): who prepared,
/// who verified, who acknowledged, the return, its verification, the condition, the defect and the day-close disposition. The stock
/// movement itself stays in the <c>DUTY_OUT</c> and <c>DUTY_IN</c> documents; this row links them to the indent.
/// </summary>
public sealed class DutyIssueLine
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid IndentId { get; set; }

    public Guid IndentLineId { get; set; }

    public Guid ItemTypeId { get; set; }

    /// <summary>The named soldier (copied from the indent line).</summary>
    public Guid PersonId { get; set; }

    /// <summary>The serial issued; null for a lot or quantity-only line.</summary>
    public Guid? SerializedItemId { get; set; }

    public Guid? LotId { get; set; }

    public int Quantity { get; set; } = 1;

    public int ReturnedQuantity { get; set; }

    /// <summary>True when the Company NCO recorded this issue directly (<c>duty.direct</c>): there is no Kote JCO counter-check, so no verifier is recorded.</summary>
    public bool IsDirect { get; set; }

    public string StatusCode { get; set; } = DutyIssueStatuses.Prepared;

    public Guid IssueDocumentId { get; set; }

    public Guid IssueDocumentLineId { get; set; }

    public Guid PreparedByUserId { get; set; }

    public DateTime PreparedAt { get; set; }

    public Guid? VerifiedByUserId { get; set; }

    public DateTime? VerifiedAt { get; set; }

    public string? VerifyRemarks { get; set; }

    /// <summary>When the DUTY_OUT document was posted and the item went OUT_ON_DUTY.</summary>
    public DateTime? IssuedAt { get; set; }

    public Guid? AcknowledgedPersonId { get; set; }

    public Guid? AcknowledgementRecordedByUserId { get; set; }

    public DateTime? AcknowledgedAt { get; set; }

    // ---- return (one return in flight at a time; earlier returns of a lot stay in their DUTY_IN documents) ----

    public Guid? ReturnDocumentId { get; set; }

    public Guid? ReturnDocumentLineId { get; set; }

    /// <summary>The serial presented at the counter; it must equal the issued serial.</summary>
    public Guid? ReturnSerializedItemId { get; set; }

    public int? ReturnQuantity { get; set; }

    public Guid? ReturnedByUserId { get; set; }

    public DateTime? ReturnedAt { get; set; }

    public Guid? ReturnVerifiedByUserId { get; set; }

    public DateTime? ReturnVerifiedAt { get; set; }

    public string? ReturnConditionCode { get; set; }

    public string? ConditionRemarks { get; set; }

    /// <summary>The maintenance defect reported for a damaged return (reported by a user holding the maintenance permission).</summary>
    public Guid? DefectId { get; set; }

    // ---- a refused return (wrong serial) is recorded, never posted ----

    public string? MismatchSerialNumber { get; set; }

    public DateTime? MismatchAt { get; set; }

    public Guid? MismatchByUserId { get; set; }

    public int MismatchCount { get; set; }

    // ---- day-close ----

    public string? DispositionCode { get; set; }

    public string? DispositionReason { get; set; }

    public Guid? DiscrepancyId { get; set; }

    public Guid? DayCloseId { get; set; }

    /// <summary>The rejection reason when the Kote JCO refuses the prepared issue.</summary>
    public string? RejectReason { get; set; }

    public long RowVersion { get; set; } = 1;
}

public static class DutyIssueStatuses
{
    /// <summary>Prepared by the Kote NCO, awaiting the Kote JCO's counter-check.</summary>
    public const string Prepared = "PREPARED";

    /// <summary>Refused by the Kote JCO; the draft document is cancelled and the serial is free again.</summary>
    public const string Rejected = "REJECTED";

    /// <summary>Verified; a controlled item then waits for its second-person approval before the stock moves.</summary>
    public const string Verified = "VERIFIED";

    /// <summary>DUTY_OUT posted: the item is OUT_ON_DUTY with the soldier.</summary>
    public const string Issued = "ISSUED";

    /// <summary>Custody passed to the Company Havildar (soldier transferred or sick); the item is still out.</summary>
    public const string HandedOver = "HANDED_OVER";

    /// <summary>A DUTY_IN is drafted and awaits the Kote JCO's verification.</summary>
    public const string ReturnPrepared = "RETURN_PREPARED";

    /// <summary>The return is verified and posted (or, for a lot, fully accounted).</summary>
    public const string Returned = "RETURNED";

    public const string Cancelled = "CANCELLED";

    public static IReadOnlyList<string> All { get; } = [Prepared, Rejected, Verified, Issued, HandedOver, ReturnPrepared, Returned, Cancelled];

    /// <summary>The item is physically out and not yet accounted for.</summary>
    public static bool IsOut(string status) => status is Issued or HandedOver or ReturnPrepared;
}

/// <summary>Day-close disposition of an issue line (<c>dmd_duty_issue_line.disposition_code</c>).</summary>
public static class DutyDispositions
{
    public const string Returned = "RETURNED";
    public const string InterimHandover = "INTERIM_HANDOVER";
    public const string OutstandingWithReason = "OUTSTANDING_WITH_REASON";
    public const string Damaged = "DAMAGED";
    public const string Discrepancy = "DISCREPANCY";
    public const string Cancelled = "CANCELLED_NO_SHOW";

    public static IReadOnlyList<string> All { get; } = [Returned, InterimHandover, OutstandingWithReason, Damaged, Discrepancy, Cancelled];
}

/// <summary>Interim custody passed from the named soldier to the Company Havildar (table <c>dmd_duty_handover</c>).</summary>
public sealed class DutyHandover
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid IssueLineId { get; set; }

    public Guid? SerializedItemId { get; set; }

    public Guid? LotId { get; set; }

    public Guid FromPersonId { get; set; }

    /// <summary>The Company Havildar who takes over custody.</summary>
    public Guid ToPersonId { get; set; }

    public DateTime HandoverAt { get; set; }

    public required string Reason { get; set; }

    public Guid RecordedByUserId { get; set; }

    public DateTime RecordedAt { get; set; }

    public Guid? VerifiedByUserId { get; set; }

    public DateTime? VerifiedAt { get; set; }

    public long RowVersion { get; set; } = 1;
}

/// <summary>The Kote JCO's end-of-day reconciliation of one unit's duty issues (table <c>dmd_duty_day_close</c>).</summary>
public sealed class DutyDayClose
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid UnitId { get; set; }

    /// <summary>The local calendar day closed.</summary>
    public DateOnly DutyDate { get; set; }

    public Guid ClosedByUserId { get; set; }

    public DateTime ClosedAt { get; set; }

    public int TotalIssueLines { get; set; }

    public int ReturnedLines { get; set; }

    public int OutstandingLines { get; set; }

    public int HandoverLines { get; set; }

    public int DamagedLines { get; set; }

    public int ExceptionCount { get; set; }

    public string StatusCode { get; set; } = DutyDayCloseStatuses.Closed;

    /// <summary>Text summary written at closing: outstanding reasons and discrepancy references.</summary>
    public string? Summary { get; set; }

    public long RowVersion { get; set; } = 1;
}

public static class DutyDayCloseStatuses
{
    public const string Closed = "CLOSED";

    public static IReadOnlyList<string> All { get; } = [Closed];
}
