namespace Inventory.Domain.Modules.Maintenance;

/// <summary>Inspection type (table <c>mnt_inspection_type</c>, T42).</summary>
public sealed class InspectionType
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string TypeCode { get; set; }

    public required string Name { get; set; }

    public string? NameLocal { get; set; }

    public int? FrequencyMonths { get; set; }

    public bool IsEventBased { get; set; }

    public bool IsActive { get; set; } = true;

    public long RowVersion { get; set; } = 1;
}

/// <summary>Versioned checklist template (table <c>mnt_checklist_template</c>, T43). Editable only in DRAFT.</summary>
public sealed class ChecklistTemplate
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string TemplateCode { get; set; }

    public int VersionNo { get; set; } = 1;

    public Guid InspectionTypeId { get; set; }

    public Guid? ItemCategoryId { get; set; }

    public required string Name { get; set; }

    public string StatusCode { get; set; } = TemplateStatuses.Draft;

    public DateOnly? EffectiveFrom { get; set; }

    public long RowVersion { get; set; } = 1;
}

/// <summary>Checklist parameter (table <c>mnt_checklist_item</c>, T44). No technical content is seeded.</summary>
public sealed class ChecklistItem
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid TemplateId { get; set; }

    public int ItemNo { get; set; }

    public required string ParameterText { get; set; }

    public string? ParameterTextLocal { get; set; }

    public string ResponseTypeCode { get; set; } = ChecklistResponseTypes.PassFail;

    public bool IsMandatory { get; set; } = true;

    /// <summary>Checklist category (<c>VerificationCategories</c>) for Inspection &amp; Verification templates; null for equipment-inspection items.</summary>
    public string? CategoryCode { get; set; }
}

/// <summary>Planned periodic inspection (table <c>mnt_schedule</c>, T45).</summary>
public sealed class InspectionSchedule
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid InspectionTypeId { get; set; }

    public Guid UnitId { get; set; }

    public Guid? StoreId { get; set; }

    public Guid? ItemCategoryId { get; set; }

    public DateOnly NextDueDate { get; set; }

    public bool IsActive { get; set; } = true;

    public long RowVersion { get; set; } = 1;
}

/// <summary>Inspection / maintenance event (table <c>mnt_inspection</c>, T46). Frozen once APPROVED or CANCELLED.</summary>
public sealed class Inspection
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string InspectionNumber { get; set; }

    public Guid InspectionTypeId { get; set; }

    public Guid? TemplateId { get; set; }

    public Guid? ScheduleId { get; set; }

    public Guid UnitId { get; set; }

    public Guid? StoreId { get; set; }

    public DateTime InspectedAt { get; set; }

    public DateTime CreatedAt { get; set; }

    public Guid? InspectorPersonId { get; set; }

    public Guid? SupervisorPersonId { get; set; }

    public string StatusCode { get; set; } = InspectionStatuses.Draft;

    public Guid? ApprovalRequestId { get; set; }

    public Guid RecordedByUserId { get; set; }

    public string? SourceReference { get; set; }

    public string? Remarks { get; set; }

    public long RowVersion { get; set; } = 1;
}

/// <summary>Item or lot covered by an inspection (table <c>mnt_inspection_item</c>, T47).</summary>
public sealed class InspectionItem
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid InspectionId { get; set; }

    public Guid? SerializedItemId { get; set; }

    public Guid? LotId { get; set; }

    public required string ResultCode { get; set; }

    public string? Remarks { get; set; }
}

/// <summary>Checklist answer (table <c>mnt_inspection_response</c>, T48).</summary>
public sealed class InspectionResponse
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid InspectionItemId { get; set; }

    public Guid ChecklistItemId { get; set; }

    public string? ResponseCode { get; set; }

    public string? ResponseText { get; set; }

    public string? Remarks { get; set; }
}

/// <summary>Defect on a serialized item (table <c>mnt_defect</c>, T49).</summary>
public sealed class Defect
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string DefectNumber { get; set; }

    public Guid SerializedItemId { get; set; }

    public Guid? DefectTypeValueId { get; set; }

    public required string Description { get; set; }

    public DateTime DetectedAt { get; set; }

    public required string SourceCode { get; set; }

    public Guid? SourceDocumentLineId { get; set; }

    public Guid? SourceInspectionItemId { get; set; }

    public Guid? ReportedByPersonId { get; set; }

    public Guid? CaseId { get; set; }

    public string StatusCode { get; set; } = DefectStatuses.Open;

    public long RowVersion { get; set; } = 1;
}

/// <summary>Maintenance (repair) case (table <c>mnt_case</c>, T50). One open case per item.</summary>
public sealed class MaintenanceCase
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string CaseNumber { get; set; }

    public Guid SerializedItemId { get; set; }

    public DateTime OpenedAt { get; set; }

    public Guid OpenedByUserId { get; set; }

    public string StatusCode { get; set; } = CaseStatuses.Open;

    public Guid? ReturnToServiceRequestId { get; set; }

    public string? OutcomeRemarks { get; set; }

    public DateTime? ClosedAt { get; set; }

    public long RowVersion { get; set; } = 1;

    public bool IsOpen => CaseStatuses.OpenStates.Contains(StatusCode);
}

/// <summary>
/// Condemnation proposal for an unserviceable item (table <c>mnt_condemnation</c>). Proposed by a technical authority,
/// approved by the approval chain; the approved record is the authority a later write-off cites. Administrative only.
/// </summary>
public sealed class Condemnation
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string CondemnationNumber { get; set; }

    public Guid SerializedItemId { get; set; }

    public Guid? CaseId { get; set; }

    public required string Reason { get; set; }

    public DateTime ProposedAt { get; set; }

    public Guid ProposedByUserId { get; set; }

    public string StatusCode { get; set; } = CondemnationStatuses.AwaitingApproval;

    public Guid? ApprovalRequestId { get; set; }

    public DateTime? DecidedAt { get; set; }

    public long RowVersion { get; set; } = 1;
}

public static class CondemnationStatuses
{
    public const string AwaitingApproval = "AWAITING_APPROVAL";
    public const string Approved = "APPROVED";
    public const string Rejected = "REJECTED";

    public static IReadOnlyList<string> All { get; } = [AwaitingApproval, Approved, Rejected];
}

/// <summary>
/// Training firing record (table <c>mnt_training_firing</c>): the training order, the pre-training inspection, the issue and return
/// documents, the post-training inspection, the cleaning of the arms before and after, and the round count reconciliation. Administrative accounting only.
/// </summary>
public sealed class TrainingFiring
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string FiringNumber { get; set; }

    public Guid UnitId { get; set; }

    public DateTime TrainingDate { get; set; }

    public required string Purpose { get; set; }

    /// <summary>The order authorising the training (required).</summary>
    public required string AuthorityReference { get; set; }

    public string StatusCode { get; set; } = FiringStatuses.Planned;

    public Guid? PreInspectionId { get; set; }

    public Guid? IssueDocumentId { get; set; }

    public Guid? ReturnDocumentId { get; set; }

    public Guid? PostInspectionId { get; set; }

    /// <summary>The cleaning of the arms recorded before the rounds are issued (an inspection of the pre-firing cleaning type).</summary>
    public Guid? PreCleaningId { get; set; }

    /// <summary>The cleaning of the arms recorded after the firing, before the firing is closed.</summary>
    public Guid? PostCleaningId { get; set; }

    public int? IssuedQuantity { get; set; }

    public int? ExpendedQuantity { get; set; }

    public int? ReturnedQuantity { get; set; }

    public DateTime CreatedAt { get; set; }

    public Guid CreatedByUserId { get; set; }

    public DateTime? ClosedAt { get; set; }

    public long RowVersion { get; set; } = 1;
}

/// <summary>Inspection type codes the training firing relies on for the cleaning of the arms.</summary>
public static class FiringCleaningTypes
{
    public const string PreFiring = "PRE_FIRING_CLEANING";
    public const string PostFiring = "POST_FIRING_CLEANING";
}

public static class FiringStatuses
{
    public const string Planned = "PLANNED";
    public const string PreInspected = "PRE_INSPECTED";
    public const string Issued = "ISSUED";
    public const string Closed = "CLOSED";
    public const string Mismatch = "MISMATCH";

    public static IReadOnlyList<string> All { get; } = [Planned, PreInspected, Issued, Closed, Mismatch];
}

/// <summary>Append-only case history entry (table <c>mnt_case_entry</c>, T51). Administrative text only.</summary>
public sealed class CaseEntry
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid CaseId { get; set; }

    public DateTime EntryAt { get; set; }

    public Guid? PersonId { get; set; }

    public required string EntryText { get; set; }

    public Guid RecordedByUserId { get; set; }

    public DateTime CreatedAt { get; set; }
}

public static class TemplateStatuses
{
    public const string Draft = "DRAFT";
    public const string Active = "ACTIVE";
    public const string Retired = "RETIRED";

    public static IReadOnlyList<string> All { get; } = [Draft, Active, Retired];
}

public static class ChecklistResponseTypes
{
    public const string PassFail = "PASS_FAIL";
    public const string PassFailNa = "PASS_FAIL_NA";
    public const string Text = "TEXT";

    public static IReadOnlyList<string> All { get; } = [PassFail, PassFailNa, Text];
}

public static class ChecklistResponses
{
    public const string Pass = "PASS";
    public const string Fail = "FAIL";
    public const string NotApplicable = "NA";

    public static IReadOnlyList<string> All { get; } = [Pass, Fail, NotApplicable];
}

public static class InspectionStatuses
{
    public const string Draft = "DRAFT";
    public const string Submitted = "SUBMITTED";
    public const string Approved = "APPROVED";
    public const string Rejected = "REJECTED";
    public const string Cancelled = "CANCELLED";

    public static IReadOnlyList<string> All { get; } = [Draft, Submitted, Approved, Rejected, Cancelled];
}

public static class InspectionResults
{
    public const string Satisfactory = "SATISFACTORY";
    public const string Defective = "DEFECTIVE";
    public const string NotInspected = "NOT_INSPECTED";

    public static IReadOnlyList<string> All { get; } = [Satisfactory, Defective, NotInspected];
}

public static class DefectSources
{
    public const string DutyReturn = "DUTY_RETURN";
    public const string Inspection = "INSPECTION";
    public const string Other = "OTHER";

    public static IReadOnlyList<string> All { get; } = [DutyReturn, Inspection, Other];
}

public static class DefectStatuses
{
    public const string Open = "OPEN";
    public const string InMaintenance = "IN_MAINTENANCE";
    public const string Rectified = "RECTIFIED";
    public const string NotRectifiable = "NOT_RECTIFIABLE";

    public static IReadOnlyList<string> All { get; } = [Open, InMaintenance, Rectified, NotRectifiable];
}

public static class CaseStatuses
{
    public const string Open = "OPEN";
    public const string InProgress = "IN_PROGRESS";
    public const string AwaitingApproval = "AWAITING_APPROVAL";
    public const string ClosedServiceable = "CLOSED_SERVICEABLE";
    public const string ClosedNotRectifiable = "CLOSED_NOT_RECTIFIABLE";
    public const string Cancelled = "CANCELLED";

    public static IReadOnlyList<string> All { get; } =
        [Open, InProgress, AwaitingApproval, ClosedServiceable, ClosedNotRectifiable, Cancelled];

    /// <summary>States covered by the one-open-case-per-item index.</summary>
    public static IReadOnlyList<string> OpenStates { get; } = [Open, InProgress, AwaitingApproval];
}
