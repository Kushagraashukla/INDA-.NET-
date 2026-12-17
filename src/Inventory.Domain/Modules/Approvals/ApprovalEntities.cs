namespace Inventory.Domain.Modules.Approvals;

/// <summary>Approval matrix rule (table <c>apr_rule</c>, T38). No thresholds or conditions (F-M4).</summary>
public sealed class ApprovalRule
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string ActionCode { get; set; }

    /// <summary>Null = installation-wide default.</summary>
    public Guid? ScopeUnitId { get; set; }

    public bool IncludeSubunits { get; set; } = true;

    public bool RequiresApproval { get; set; } = true;

    public DateOnly EffectiveFrom { get; set; }

    public DateOnly? EffectiveTo { get; set; }

    public string? Remarks { get; set; }

    public long RowVersion { get; set; } = 1;

    public bool IsEffectiveOn(DateOnly date) => EffectiveFrom <= date && (EffectiveTo is null || date <= EffectiveTo);
}

/// <summary>Step of an approval rule (table <c>apr_rule_step</c>, T39): a role or an appointment.</summary>
public sealed class ApprovalRuleStep
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid RuleId { get; set; }

    public int StepNo { get; set; }

    public Guid? RequiredRoleId { get; set; }

    public Guid? RequiredAppointmentId { get; set; }

    public bool AllowPriorStepApprover { get; set; }

    /// <summary>What the step's decider does (<see cref="StepActions"/>); the decision itself is approve, return or reject.</summary>
    public string StepActionCode { get; set; } = StepActions.Approve;
}

/// <summary>Approval request for one subject (table <c>apr_request</c>, T40). Frozen once decided.</summary>
public sealed class ApprovalRequest
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string ActionCode { get; set; }

    /// <summary>Untyped subject reference (§5.4), e.g. <c>trx_document</c>.</summary>
    public required string SubjectType { get; set; }

    public Guid SubjectId { get; set; }

    public required string SubjectReference { get; set; }

    public Guid ScopeUnitId { get; set; }

    /// <summary>Null when the installation default applied (V-18).</summary>
    public Guid? RuleId { get; set; }

    public Guid MakerUserId { get; set; }

    public string StatusCode { get; set; } = ApprovalRequestStatuses.Pending;

    public DateTime SubmittedAt { get; set; }

    public DateTime? CompletedAt { get; set; }

    public long RowVersion { get; set; } = 1;
}

/// <summary>Snapshot of one step of a request and its decision (table <c>apr_request_step</c>, T41).</summary>
public sealed class ApprovalRequestStep
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid RequestId { get; set; }

    public int StepNo { get; set; }

    public Guid? RequiredRoleId { get; set; }

    public Guid? RequiredAppointmentId { get; set; }

    public bool AllowPriorStepApprover { get; set; }

    /// <summary>Snapshot of the rule step's action (<see cref="StepActions"/>).</summary>
    public string StepActionCode { get; set; } = StepActions.Approve;

    public string? DecisionCode { get; set; }

    public Guid? DecidedByUserId { get; set; }

    public Guid? ActingAppointmentId { get; set; }

    public DateTime? DecidedAt { get; set; }

    public string? Remarks { get; set; }
}

public static class ApprovalRequestStatuses
{
    public const string Pending = "PENDING";
    public const string Approved = "APPROVED";
    public const string Rejected = "REJECTED";
    public const string Withdrawn = "WITHDRAWN";

    public static IReadOnlyList<string> All { get; } = [Pending, Approved, Rejected, Withdrawn];
}

public static class ApprovalDecisions
{
    public const string Approved = "APPROVED";
    public const string Rejected = "REJECTED";

    /// <summary>Sent back to the maker for correction; the request ends and the subject may be corrected and resubmitted.</summary>
    public const string Returned = "RETURNED";

    public static IReadOnlyList<string> All { get; } = [Approved, Rejected, Returned];
}

/// <summary>
/// What the decider of a step does (<c>step_action_code</c>). The actions are kept distinct so a
/// verification is never recorded or shown as an approval; each still ends with a decision.
/// </summary>
public static class StepActions
{
    public const string Verify = "VERIFY";
    public const string Prepare = "PREPARE";
    public const string Review = "REVIEW";
    public const string Approve = "APPROVE";
    public const string Authorise = "AUTHORISE";

    public static IReadOnlyList<string> All { get; } = [Verify, Prepare, Review, Approve, Authorise];
}

/// <summary>Fixed non-document action codes (§4.8).</summary>
public static class ApprovalActions
{
    public const string PeriodReopen = "TRX.PERIOD_REOPEN";
    public const string Inspection = "MNT.INSPECTION";
    public const string ReturnToService = "MNT.RETURN_TO_SERVICE";
    public const string Resolution = "REC.RESOLUTION";
    public const string Condemnation = "MNT.CONDEMNATION";
    public const string LossInquiry = "REC.LOSS_INQUIRY";
    public const string PrivateArm = "REC.PRIVATE_ARM";
    public const string SopRevision = "REC.SOP_REVISION";
    public const string Demand = "DMD.DEMAND";
    public const string PermanentIssue = "DMD.PERMANENT_ISSUE";
    public const string DutyIndent = "DMD.DUTY_INDENT";
    public const string Registration = "PER.REGISTRATION";
}

/// <summary>Subject types stored in <c>apr_request.subject_type</c>.</summary>
public static class ApprovalSubjects
{
    public const string Document = "trx_document";
    public const string Inspection = "mnt_inspection";
    public const string MaintenanceCase = "mnt_case";
    public const string Condemnation = "mnt_condemnation";
    public const string LossReport = "rec_loss_report";
    public const string PrivateArm = "rec_private_arm";
    public const string ControlledDocument = "rec_controlled_document";
    public const string Discrepancy = "rec_discrepancy";
    public const string Demand = "dmd_demand";
    public const string PermanentIssue = "dmd_permanent_issue";
    public const string DutyIndent = "dmd_duty_indent";
    public const string Person = "per_person";
}
