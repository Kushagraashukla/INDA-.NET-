namespace Inventory.Domain.Modules.Reconciliation;

/// <summary>Stock verification session (table <c>rec_verification</c>, T52). Frozen once COMPLETED or CANCELLED.</summary>
public sealed class Verification
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string VerificationNumber { get; set; }

    public Guid UnitId { get; set; }

    public Guid? StoreId { get; set; }

    public Guid? VerificationTypeValueId { get; set; }

    public DateTime StartedAt { get; set; }

    public DateTime? CompletedAt { get; set; }

    public string StatusCode { get; set; } = VerificationStatuses.Open;

    public Guid RecordedByUserId { get; set; }

    public string? SourceReference { get; set; }

    public string? Remarks { get; set; }

    public long RowVersion { get; set; } = 1;
}

/// <summary>Board member of a verification (table <c>rec_verification_member</c>, T53).</summary>
public sealed class VerificationMember
{
    public Guid VerificationId { get; set; }

    public Guid PersonId { get; set; }

    public string? MemberRole { get; set; }
}

/// <summary>Book vs counted quantity (table <c>rec_count_line</c>, T54).</summary>
public sealed class CountLine
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid VerificationId { get; set; }

    public Guid ItemTypeId { get; set; }

    public Guid? SerializedItemId { get; set; }

    public Guid? LotId { get; set; }

    /// <summary>Ledger position when counting started.</summary>
    public int BookQuantity { get; set; }

    /// <summary>Ledger watermark of that snapshot.</summary>
    public long BookEntrySeq { get; set; }

    public int CountedQuantity { get; set; }

    public string? Remarks { get; set; }

    public int Difference => CountedQuantity - BookQuantity;
}

/// <summary>Discrepancy and its resolution (table <c>rec_discrepancy</c>, T55). Flags an issue; never determines guilt.</summary>
public sealed class Discrepancy
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string DiscrepancyNumber { get; set; }

    public required string DiscrepancyTypeCode { get; set; }

    public Guid UnitId { get; set; }

    public Guid? StoreId { get; set; }

    public Guid ItemTypeId { get; set; }

    public Guid? SerializedItemId { get; set; }

    public Guid? LotId { get; set; }

    /// <summary>Signed: negative = short, positive = excess.</summary>
    public int QuantityDifference { get; set; }

    public required string SourceCode { get; set; }

    public Guid? SourceCountLineId { get; set; }

    public Guid? SourceDocumentLineId { get; set; }

    public Guid? ResponsiblePersonId { get; set; }

    public Guid? PersonnelFlagId { get; set; }

    public DateTime DetectedAt { get; set; }

    public string StatusCode { get; set; } = DiscrepancyStatuses.Open;

    public string? ResolutionCode { get; set; }

    public string? ResolutionRemarks { get; set; }

    public Guid? ResolutionDocumentId { get; set; }

    public Guid? ApprovalRequestId { get; set; }

    public DateTime? ResolvedAt { get; set; }

    public Guid RecordedByUserId { get; set; }

    public long RowVersion { get; set; } = 1;

    public bool IsFinal => StatusCode is DiscrepancyStatuses.Resolved or DiscrepancyStatuses.Cancelled;
}

/// <summary>Append-only investigation note (table <c>rec_discrepancy_note</c>, T56).</summary>
public sealed class DiscrepancyNote
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid DiscrepancyId { get; set; }

    public DateTime NotedAt { get; set; }

    public required string NoteText { get; set; }

    public Guid RecordedByUserId { get; set; }
}

public static class VerificationStatuses
{
    public const string Open = "OPEN";
    public const string Completed = "COMPLETED";
    public const string Cancelled = "CANCELLED";

    public static IReadOnlyList<string> All { get; } = [Open, Completed, Cancelled];
}

/// <summary>
/// Mode tags stored inside <see cref="Verification.Remarks"/> so annual and blind-count verifications survive restarts
/// and enforce blind counting without altering the approved database schema.
/// </summary>
public static class VerificationModes
{
    public const string BlindCountTag = "[BLIND_COUNT]";
    public const string AnnualTag = "[ANNUAL]";

    public static bool IsBlindCount(string? remarks) =>
        remarks is not null && remarks.Contains(BlindCountTag, StringComparison.Ordinal);

    public static bool IsAnnual(string? remarks) =>
        remarks is not null && remarks.Contains(AnnualTag, StringComparison.Ordinal);

    public static string? Apply(string? remarks, bool isAnnual, bool isBlindCount)
    {
        var text = Strip(remarks);
        var tags = new List<string>(2);
        if (isAnnual)
        {
            tags.Add(AnnualTag);
        }

        if (isBlindCount)
        {
            tags.Add(BlindCountTag);
        }

        if (tags.Count == 0)
        {
            return text;
        }

        var prefix = string.Join(' ', tags);
        return string.IsNullOrWhiteSpace(text) ? prefix : $"{prefix} {text}";
    }

    public static string? Strip(string? remarks)
    {
        if (string.IsNullOrWhiteSpace(remarks))
        {
            return null;
        }

        var cleaned = remarks
            .Replace(AnnualTag, string.Empty, StringComparison.Ordinal)
            .Replace(BlindCountTag, string.Empty, StringComparison.Ordinal)
            .Trim();
        return cleaned.Length == 0 ? null : cleaned;
    }
}

public static class DiscrepancyTypes
{
    public const string MissingItem = "MISSING_ITEM";
    public const string QuantityShort = "QUANTITY_SHORT";
    public const string QuantityExcess = "QUANTITY_EXCESS";
    public const string CasesShort = "CASES_SHORT";
    public const string IdentifierMismatch = "IDENTIFIER_MISMATCH";
    public const string Other = "OTHER";

    public static IReadOnlyList<string> All { get; } = [MissingItem, QuantityShort, QuantityExcess, CasesShort, IdentifierMismatch, Other];
}

public static class DiscrepancySources
{
    public const string Verification = "VERIFICATION";
    public const string DutyReturn = "DUTY_RETURN";
    public const string Other = "OTHER";

    public static IReadOnlyList<string> All { get; } = [Verification, DutyReturn, Other];
}

public static class DiscrepancyStatuses
{
    public const string Open = "OPEN";
    public const string UnderInvestigation = "UNDER_INVESTIGATION";
    public const string PendingApproval = "PENDING_APPROVAL";
    public const string Resolved = "RESOLVED";
    public const string Cancelled = "CANCELLED";

    public static IReadOnlyList<string> All { get; } = [Open, UnderInvestigation, PendingApproval, Resolved, Cancelled];
}

public static class DiscrepancyResolutions
{
    public const string Recovered = "RECOVERED";
    public const string Adjusted = "ADJUSTED";
    public const string WrittenOff = "WRITTEN_OFF";
    public const string Explained = "EXPLAINED";

    public static IReadOnlyList<string> All { get; } = [Recovered, Adjusted, WrittenOff, Explained];

    /// <summary>Resolutions that must reference a ledger document.</summary>
    public static bool NeedsDocument(string code) => code is Adjusted or WrittenOff;
}

/// <summary>
/// Loss or damage report (table <c>rec_loss_report</c>, Kote SOP W-12). Reported at once; an inquiry is ordered only through the
/// approval chain (the CO's order); closed with written findings. A report states what happened, it never determines guilt.
/// </summary>
public sealed class LossReport
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string ReportNumber { get; set; }

    public Guid UnitId { get; set; }

    public Guid ItemTypeId { get; set; }

    public Guid? SerializedItemId { get; set; }

    public int Quantity { get; set; }

    public required string KindCode { get; set; }

    public DateTime DiscoveredAt { get; set; }

    public required string Circumstances { get; set; }

    public DateTime ReportedAt { get; set; }

    public Guid ReportedByUserId { get; set; }

    public string StatusCode { get; set; } = LossStatuses.Reported;

    public Guid? InquiryRequestId { get; set; }

    public DateTime? InquiryOrderedAt { get; set; }

    public string? Findings { get; set; }

    public DateTime? ClosedAt { get; set; }

    public long RowVersion { get; set; } = 1;
}

public static class LossKinds
{
    public const string Loss = "LOSS";
    public const string Damage = "DAMAGE";

    public static IReadOnlyList<string> All { get; } = [Loss, Damage];
}

public static class LossStatuses
{
    public const string Reported = "REPORTED";
    public const string OrderPending = "ORDER_PENDING";
    public const string InquiryOrdered = "INQUIRY_ORDERED";
    public const string Closed = "CLOSED";

    public static IReadOnlyList<string> All { get; } = [Reported, OrderPending, InquiryOrdered, Closed];
}

/// <summary>
/// Appointment handover/takeover (table <c>rec_handover</c>, Kote SOP W-19, register 3, Annex A): the outgoing holder hands the charge of an
/// appointment to the incoming holder after a completed stock verification, and only the incoming holder accepts or disputes it.
/// </summary>
public sealed class Handover
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string HandoverNumber { get; set; }

    public Guid UnitId { get; set; }

    public Guid AppointmentId { get; set; }

    public Guid OutgoingPersonId { get; set; }

    public Guid IncomingPersonId { get; set; }

    /// <summary>The order directing the handover (required).</summary>
    public required string AuthorityReference { get; set; }

    public string StatusCode { get; set; } = HandoverStatuses.Initiated;

    public DateTime InitiatedAt { get; set; }

    public Guid InitiatedByUserId { get; set; }

    public Guid? VerificationId { get; set; }

    public DateTime? DecidedAt { get; set; }

    public Guid? DecidedByUserId { get; set; }

    public string? Remarks { get; set; }

    public long RowVersion { get; set; } = 1;
}

public static class HandoverStatuses
{
    public const string Initiated = "INITIATED";
    public const string Counted = "COUNTED";
    public const string Accepted = "ACCEPTED";
    public const string Disputed = "DISPUTED";

    public static IReadOnlyList<string> All { get; } = [Initiated, Counted, Accepted, Disputed];
}

/// <summary>
/// Privately owned arm kept in the unit's custody (table <c>rec_private_arm</c>, Kote SOP W-20, register 14). Administrative record only:
/// owner, description, serial and licence reference; authorised through the approval chain before any deposit is accepted.
/// </summary>
public sealed class PrivateArm
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string ArmNumber { get; set; }

    public Guid UnitId { get; set; }

    public Guid OwnerPersonId { get; set; }

    public required string Description { get; set; }

    public required string SerialNumber { get; set; }

    public required string LicenceReference { get; set; }

    public string StatusCode { get; set; } = PrivateArmStatuses.AwaitingApproval;

    public Guid? ApprovalRequestId { get; set; }

    public DateTime RegisteredAt { get; set; }

    public Guid RegisteredByUserId { get; set; }

    public long RowVersion { get; set; } = 1;
}

/// <summary>Append-only deposit or withdrawal of a private arm (table <c>rec_private_arm_movement</c>, register 15).</summary>
public sealed class PrivateArmMovement
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid PrivateArmId { get; set; }

    public required string KindCode { get; set; }

    public DateTime MovedAt { get; set; }

    public Guid RecordedByUserId { get; set; }

    public string? Remarks { get; set; }
}

public static class PrivateArmStatuses
{
    public const string AwaitingApproval = "AWAITING_APPROVAL";
    public const string Authorised = "AUTHORISED";
    public const string Rejected = "REJECTED";

    public static IReadOnlyList<string> All { get; } = [AwaitingApproval, Authorised, Rejected];
}

public static class PrivateArmMovements
{
    public const string Deposit = "DEPOSIT";
    public const string Withdraw = "WITHDRAW";

    public static IReadOnlyList<string> All { get; } = [Deposit, Withdraw];
}

/// <summary>
/// Controlled document of the library (table <c>rec_controlled_document</c>, Kote SOP §22, W-22, Annex F): the SOP itself, orders and annexures.
/// A revision is a new version that becomes current only when approved; the previous version is then superseded and stays on file.
/// </summary>
public sealed class ControlledDocument
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string DocumentCode { get; set; }

    public int VersionNo { get; set; } = 1;

    public required string Title { get; set; }

    public required string CategoryCode { get; set; }

    public required string Summary { get; set; }

    public DateTime IssuedOn { get; set; }

    public DateTime? ReviewDueOn { get; set; }

    public string StatusCode { get; set; } = ControlledDocumentStatuses.AwaitingApproval;

    public Guid? SupersedesId { get; set; }

    public Guid UnitId { get; set; }

    public Guid? ApprovalRequestId { get; set; }

    public Guid ProposedByUserId { get; set; }

    public DateTime ProposedAt { get; set; }

    public long RowVersion { get; set; } = 1;
}

public static class ControlledDocumentStatuses
{
    public const string AwaitingApproval = "AWAITING_APPROVAL";
    public const string Current = "CURRENT";
    public const string Superseded = "SUPERSEDED";
    public const string Rejected = "REJECTED";

    public static IReadOnlyList<string> All { get; } = [AwaitingApproval, Current, Superseded, Rejected];
}

public static class ControlledDocumentCategories
{
    public const string Sop = "SOP";
    public const string Order = "ORDER";
    public const string Annexure = "ANNEXURE";
    public const string Other = "OTHER";

    public static IReadOnlyList<string> All { get; } = [Sop, Order, Annexure, Other];
}

/// <summary>
/// A decision of the monthly review (Kote SOP Annex E) that becomes a tracked action with an owner and a target date. Open until the owner
/// reports it done; never deleted.
/// </summary>
public sealed class ReviewAction
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string ActionNumber { get; set; }

    public Guid UnitId { get; set; }

    /// <summary>Month reviewed, <c>YYYY-MM</c>.</summary>
    public required string ReviewMonth { get; set; }

    public required string Decision { get; set; }

    public Guid OwnerPersonId { get; set; }

    public DateOnly TargetDate { get; set; }

    public string StatusCode { get; set; } = ReviewActionStatuses.Open;

    public DateTime RecordedAt { get; set; }

    public Guid RecordedByUserId { get; set; }

    public DateTime? CompletedAt { get; set; }

    public string? CompletionRemarks { get; set; }

    /// <summary><c>REVIEW</c> (a decision of the monthly review, Annex E) or <c>OBSERVATION</c> (an inspection observation with corrective action, Annex C).</summary>
    public string KindCode { get; set; } = ReviewActionKinds.Review;

    /// <summary>Annex C: the inspection observation (the corrective action is <see cref="Decision"/>).</summary>
    public string? Observation { get; set; }

    /// <summary>Annex C: risk or implication.</summary>
    public string? Risk { get; set; }

    public Guid? InspectionId { get; set; }

    /// <summary>Annex C: the reviewing authority who accepted the closure evidence (never the person who recorded the observation).</summary>
    public Guid? ReviewedByUserId { get; set; }

    public DateTime? ReviewedAt { get; set; }

    public long RowVersion { get; set; } = 1;
}

public static class ReviewActionKinds
{
    public const string Review = "REVIEW";
    public const string Observation = "OBSERVATION";

    public static IReadOnlyList<string> All { get; } = [Review, Observation];
}

public static class ReviewActionStatuses
{
    public const string Open = "OPEN";
    public const string Done = "DONE";

    public static IReadOnlyList<string> All { get; } = [Open, Done];
}

/// <summary>Derived workflow state of an inspection observation (Annex C) over the stored status and review timestamp.</summary>
public static class ObservationStates
{
    public const string Open = "OPEN";
    public const string AwaitingReview = "AWAITING_REVIEW";
    public const string Closed = "CLOSED";

    public static string Of(string statusCode, DateTime? reviewedAt) =>
        statusCode == ReviewActionStatuses.Done
            ? reviewedAt is not null ? Closed : AwaitingReview
            : Open;
}

/// <summary>
/// A role that goes with an appointment (Kote SOP: permissions follow the appointment). When a handover of the appointment is accepted, the
/// outgoing holder's grants of these roles end and the incoming holder receives them for the same unit.
/// </summary>
public sealed class AppointmentRole
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid AppointmentId { get; set; }

    public Guid RoleId { get; set; }

    public long RowVersion { get; set; } = 1;
}

/// <summary>
/// A board or investigation (Kote SOP: only on the commanding officer's order). It cannot be opened without the order reference and the
/// permission to order one; it is closed with written findings. It looks into facts and never determines guilt.
/// </summary>
public sealed class Board
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string BoardNumber { get; set; }

    public Guid UnitId { get; set; }

    public required string KindCode { get; set; }

    public required string Purpose { get; set; }

    /// <summary>The commanding officer's order that convenes the board.</summary>
    public required string OrderReference { get; set; }

    public Guid OrderedByUserId { get; set; }

    public DateTime OrderedAt { get; set; }

    /// <summary>Optional link to what is being looked into (a loss report or a discrepancy).</summary>
    public string? SubjectType { get; set; }

    public Guid? SubjectId { get; set; }

    public string StatusCode { get; set; } = BoardStatuses.Open;

    public string? Findings { get; set; }

    public DateTime? ClosedAt { get; set; }

    public long RowVersion { get; set; } = 1;
}

public static class BoardKinds
{
    public const string Inquiry = "INQUIRY";
    public const string Survey = "SURVEY";
    public const string Verification = "VERIFICATION";

    public static IReadOnlyList<string> All { get; } = [Inquiry, Survey, Verification];
}

public static class BoardStatuses
{
    public const string Open = "OPEN";
    public const string Closed = "CLOSED";

    public static IReadOnlyList<string> All { get; } = [Open, Closed];
}
