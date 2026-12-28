namespace Inventory.Domain.Modules.Inspections;

// Inspection & Verification workflow (tables ver_*). Administrative compliance inspections: a schedule generates occurrences, a coordinator
// assigns an inspector, the inspector completes a checklist and records observations, a reviewing authority accepts or returns the report,
// and every observation is carried to a verified closure. Nothing here is deleted; history is append-only (ver_event).

/// <summary>Frequencies are independent of the inspection type (a Technical Inspection can be monthly or quarterly).</summary>
public static class VerificationFrequencies
{
    public const string Daily = "DAILY";
    public const string Weekly = "WEEKLY";
    public const string Monthly = "MONTHLY";
    public const string Quarterly = "QUARTERLY";
    public const string HalfYearly = "HALF_YEARLY";
    public const string Yearly = "YEARLY";

    public static IReadOnlyList<string> All { get; } = [Daily, Weekly, Monthly, Quarterly, HalfYearly, Yearly];

    /// <summary>
    /// The due date of occurrence number <paramref name="index"/> (0 = the anchor date itself). Always computed from the anchor, never from
    /// the previous date, so a month-end anchor (31 Jan) does not drift (28 Feb, 31 Mar, 30 Apr ...) and 29 Feb returns on 28 Feb in
    /// common years and 29 Feb again in leap years.
    /// </summary>
    public static DateOnly DueDate(DateOnly anchor, string frequency, int index) => frequency switch
    {
        Daily => anchor.AddDays(index),
        Weekly => anchor.AddDays(7 * index),
        Monthly => anchor.AddMonths(index),
        Quarterly => anchor.AddMonths(3 * index),
        HalfYearly => anchor.AddMonths(6 * index),
        Yearly => anchor.AddYears(index),
        _ => throw new ArgumentOutOfRangeException(nameof(frequency), frequency, "Unknown inspection frequency."),
    };
}

/// <summary>How a generated occurrence gets its inspector.</summary>
public static class VerificationAssignmentPolicies
{
    /// <summary>Goes to the coordinator's assignment queue.</summary>
    public const string Coordinator = "COORDINATOR";

    /// <summary>Assigned automatically to the current valid holder of <c>ResponsibleAppointmentId</c> (e.g. the Armourer's daily inspection).</summary>
    public const string StandingAppointment = "STANDING_APPOINTMENT";

    public static IReadOnlyList<string> All { get; } = [Coordinator, StandingAppointment];
}

public static class VerificationScheduleStatuses
{
    public const string Active = "ACTIVE";
    public const string Suspended = "SUSPENDED";

    public static IReadOnlyList<string> All { get; } = [Active, Suspended];
}

public static class VerificationSources
{
    public const string Scheduled = "SCHEDULED";
    public const string Special = "SPECIAL";

    public static IReadOnlyList<string> All { get; } = [Scheduled, Special];
}

public static class OccurrenceStatuses
{
    public const string AwaitingAssignment = "AWAITING_ASSIGNMENT";

    /// <summary>The Initial Authority's documentation check (stage 2). The inspector is already chosen but waits.</summary>
    public const string DocumentationCheck = "DOCUMENTATION_CHECK";

    /// <summary>Preliminary check done (or none required): waiting for the inspector to start the inspection (stage 3).</summary>
    public const string Assigned = "ASSIGNED";
    public const string InProgress = "IN_PROGRESS";
    public const string Submitted = "SUBMITTED";
    public const string Returned = "RETURNED";
    public const string UnderReview = "UNDER_REVIEW";
    public const string Accepted = "ACCEPTED";
    public const string Closed = "CLOSED";
    public const string Cancelled = "CANCELLED";

    public static IReadOnlyList<string> All { get; } =
        [AwaitingAssignment, DocumentationCheck, Assigned, InProgress, Submitted, Returned, UnderReview, Accepted, Closed, Cancelled];

    /// <summary>States in which the inspector may still change the checklist.</summary>
    public static bool IsEditable(string status) => status is InProgress or Returned;

    public static bool IsFinished(string status) => status is Closed or Cancelled;
}

public static class VerificationResponses
{
    public const string Compliant = "COMPLIANT";
    public const string NonCompliant = "NON_COMPLIANT";
    public const string NotApplicable = "NOT_APPLICABLE";

    public static IReadOnlyList<string> All { get; } = [Compliant, NonCompliant, NotApplicable];
}

public static class VerificationCategories
{
    public const string Documentation = "DOCUMENTATION";
    public const string InventoryAccounting = "INVENTORY_ACCOUNTING";
    public const string Maintenance = "MAINTENANCE";
    public const string AmmunitionAccounting = "AMMUNITION_ACCOUNTING";
    public const string Administration = "ADMINISTRATION";

    public static IReadOnlyList<string> All { get; } = [Documentation, InventoryAccounting, Maintenance, AmmunitionAccounting, Administration];
}

public static class VerificationSeverities
{
    public const string Low = "LOW";
    public const string Medium = "MEDIUM";
    public const string High = "HIGH";

    public static IReadOnlyList<string> All { get; } = [Low, Medium, High];
}

public static class VerificationObservationStatuses
{
    public const string Open = "OPEN";
    public const string Assigned = "ASSIGNED";
    public const string InProgress = "IN_PROGRESS";
    public const string SubmittedForClosure = "SUBMITTED_FOR_CLOSURE";
    public const string ClosureVerification = "CLOSURE_VERIFICATION";
    public const string Closed = "CLOSED";
    public const string Cancelled = "CANCELLED";

    public static IReadOnlyList<string> All { get; } = [Open, Assigned, InProgress, SubmittedForClosure, ClosureVerification, Closed, Cancelled];

    /// <summary>Still needs work (not closed or withdrawn).</summary>
    public static bool IsLive(string status) => status is not (Closed or Cancelled);
}

public static class VerificationExceptionStatuses
{
    public const string Open = "OPEN";
    public const string Resolved = "RESOLVED";

    public static IReadOnlyList<string> All { get; } = [Open, Resolved];
}

public static class VerificationEntityKinds
{
    public const string Schedule = "SCHEDULE";
    public const string Occurrence = "OCCURRENCE";
    public const string Observation = "OBSERVATION";

    public static IReadOnlyList<string> All { get; } = [Schedule, Occurrence, Observation];
}

/// <summary>
/// A recurring inspection (table <c>ver_schedule</c>): type + frequency + scope + responsible appointment. Occurrence <c>n</c> falls due on
/// <c>DueDate(AnchorDate, Frequency, n)</c>; <see cref="NextIndex"/> is the next one not yet generated.
/// </summary>
public sealed class VerificationSchedule
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string ScheduleNumber { get; set; }

    public Guid InspectionTypeId { get; set; }

    public required string FrequencyCode { get; set; }

    public Guid UnitId { get; set; }

    public required string ScopeText { get; set; }

    /// <summary>The checklist template used; null = the inspection type's active template at generation time.</summary>
    public Guid? TemplateId { get; set; }

    /// <summary>Appointment that conducts the inspection when <see cref="AssignmentPolicyCode"/> is <c>STANDING_APPOINTMENT</c>.</summary>
    public Guid? ResponsibleAppointmentId { get; set; }

    public string AssignmentPolicyCode { get; set; } = VerificationAssignmentPolicies.Coordinator;

    /// <summary>The coordinator's chosen team for every inspection this schedule generates. Each person is re-checked for eligibility when an inspection is generated.</summary>
    public Guid? DefaultInitialAuthorityUserId { get; set; }

    public Guid? DefaultInspectorUserId { get; set; }

    public Guid? DefaultReviewerUserId { get; set; }

    public DateOnly AnchorDate { get; set; }

    public int NextIndex { get; set; }

    /// <summary>Days before the due date at which the occurrence is created (0 for a daily inspection).</summary>
    public int LeadDays { get; set; }

    public string StatusCode { get; set; } = VerificationScheduleStatuses.Active;

    public string? AuthorityReference { get; set; }

    public Guid CreatedByUserId { get; set; }

    public DateTime CreatedAt { get; set; }

    public long RowVersion { get; set; } = 1;

    public DateOnly NextDueDate => VerificationFrequencies.DueDate(AnchorDate, FrequencyCode, NextIndex);
}

/// <summary>
/// One inspection to be carried out (table <c>ver_occurrence</c>): generated by a schedule or ordered as a special inspection. A unique index
/// on (schedule, due date) makes generation idempotent.
/// </summary>
public sealed class VerificationOccurrence
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string OccurrenceNumber { get; set; }

    public required string SourceCode { get; set; }

    public Guid? ScheduleId { get; set; }

    public Guid InspectionTypeId { get; set; }

    public string? FrequencyCode { get; set; }

    public Guid? TemplateId { get; set; }

    public Guid UnitId { get; set; }

    public required string ScopeText { get; set; }

    public DateOnly DueDate { get; set; }

    public string StatusCode { get; set; } = OccurrenceStatuses.AwaitingAssignment;

    // special inspection
    public string? Reason { get; set; }

    public string? OrderReference { get; set; }

    public string? PriorityCode { get; set; }

    public Guid? RequestedByUserId { get; set; }

    // assignment
    public Guid? AssignedInspectorUserId { get; set; }

    public Guid? AssignedByUserId { get; set; }

    public DateTime? AssignedAt { get; set; }

    /// <summary>Stage 2: the Initial Authority chosen by the coordinator (null only on inspections created before this stage existed).</summary>
    public Guid? InitialAuthorityUserId { get; set; }

    public string? InitialAuthorityRef { get; set; }

    public DateTime? PreliminarySubmittedAt { get; set; }

    public string? PreliminaryRemarks { get; set; }

    /// <summary>Stage 4: the Reviewing Authority chosen by the coordinator. Only this person may review (null only on older inspections).</summary>
    public Guid? ReviewingAuthorityUserId { get; set; }

    public int ReassignmentCount { get; set; }

    // execution
    public DateTime? StartedAt { get; set; }

    public DateTime? SubmittedAt { get; set; }

    public int SubmissionCount { get; set; }

    public string? SummaryRemarks { get; set; }

    // review
    public Guid? ReviewerUserId { get; set; }

    /// <summary>Authority entry (order reference) the inspector / reviewer acted under, frozen when they acted.</summary>
    public string? InspectorAuthorityRef { get; set; }

    public string? ReviewerAuthorityRef { get; set; }

    public DateTime? ReviewStartedAt { get; set; }

    public DateTime? DecidedAt { get; set; }

    public string? DecisionRemarks { get; set; }

    public DateTime? ClosedAt { get; set; }

    public Guid? ClosedByUserId { get; set; }

    public DateTime? EscalatedAt { get; set; }

    public DateTime CreatedAt { get; set; }

    public long RowVersion { get; set; } = 1;
}

/// <summary>
/// A checklist answer (table <c>ver_response</c>). The item text and category are copied from the template when the inspection starts, so
/// a later template revision never alters a historical result.
/// </summary>
public sealed class VerificationResponse
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid OccurrenceId { get; set; }

    public Guid ChecklistItemId { get; set; }

    public int ItemNo { get; set; }

    public required string CategoryCode { get; set; }

    public required string ItemText { get; set; }

    public bool IsMandatory { get; set; } = true;

    public string? ResponseCode { get; set; }

    /// <summary>The reason (not applicable) or the finding (non-compliant).</summary>
    public string? Remarks { get; set; }

    public DateTime? AnsweredAt { get; set; }

    /// <summary>Who answered: the Initial Authority for a preliminary check item, otherwise the inspector.</summary>
    public Guid? AnsweredByUserId { get; set; }

    public long RowVersion { get; set; } = 1;
}

/// <summary>
/// A durable observation with its corrective action (table <c>ver_observation</c>). It outlives the inspection that raised it.
/// </summary>
public sealed class VerificationObservation
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string ObservationNumber { get; set; }

    public Guid OccurrenceId { get; set; }

    public Guid UnitId { get; set; }

    public Guid? ResponseId { get; set; }

    public required string CategoryCode { get; set; }

    public required string Description { get; set; }

    public string SeverityCode { get; set; } = VerificationSeverities.Medium;

    public Guid? ActionOwnerUserId { get; set; }

    public DateOnly? TargetDate { get; set; }

    public string StatusCode { get; set; } = VerificationObservationStatuses.Open;

    public string? EvidenceReference { get; set; }

    public Guid RecordedByUserId { get; set; }

    public DateTime RecordedAt { get; set; }

    public string? ClosureRemarks { get; set; }

    public string? ClosureEvidenceReference { get; set; }

    public DateTime? SubmittedForClosureAt { get; set; }

    public Guid? VerifiedByUserId { get; set; }

    /// <summary>Authority entry (order reference) the owner / verifier acted under, frozen when they acted.</summary>
    public string? OwnerAuthorityRef { get; set; }

    public string? VerifierAuthorityRef { get; set; }

    public DateTime? ClosedAt { get; set; }

    public int ReopenCount { get; set; }

    public DateTime? EscalatedAt { get; set; }

    public long RowVersion { get; set; } = 1;
}

/// <summary>Append-only history of every transition (table <c>ver_event</c>).</summary>
public sealed class VerificationEvent
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string EntityKind { get; set; }

    public Guid EntityId { get; set; }

    public Guid? OccurrenceId { get; set; }

    public required string ActionCode { get; set; }

    public string? FromStatus { get; set; }

    public string? ToStatus { get; set; }

    public Guid? ActorUserId { get; set; }

    public string? Detail { get; set; }

    public DateTime At { get; set; }
}

/// <summary>
/// A visible problem that stopped automatic work (table <c>ver_exception</c>), e.g. no valid holder of the responsible appointment.
/// Raised once per (schedule, due date) and shown to the coordinator until resolved.
/// </summary>
public sealed class VerificationException
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid UnitId { get; set; }

    public Guid? ScheduleId { get; set; }

    public Guid? OccurrenceId { get; set; }

    public DateOnly DueDate { get; set; }

    public required string Reason { get; set; }

    public string StatusCode { get; set; } = VerificationExceptionStatuses.Open;

    public DateTime RaisedAt { get; set; }

    public DateTime? ResolvedAt { get; set; }

    public Guid? ResolvedByUserId { get; set; }

    public long RowVersion { get; set; } = 1;
}

/// <summary>Responsibilities an authority entry can grant.</summary>
public static class VerificationResponsibilities
{
    public const string Inspector = "INSPECTOR";
    public const string Reviewer = "REVIEWER";
    public const string InitialAuthority = "INITIAL_AUTHORITY";
    public const string ActionOwner = "ACTION_OWNER";
    public const string Verifier = "VERIFIER";

    public static IReadOnlyList<string> All { get; } = [Inspector, Reviewer, InitialAuthority, ActionOwner, Verifier];
}

public static class VerificationAuthorityStatuses
{
    public const string Active = "ACTIVE";
    public const string Withdrawn = "WITHDRAWN";

    public static IReadOnlyList<string> All { get; } = [Active, Withdrawn];
}

/// <summary>
/// One entry of the authority / appointment configuration (table <c>ver_authority</c>): who may act as inspector, reviewing authority, action owner or verifying
/// authority, for which inspection type (and observation category), over which unit, under which order. Entered by an authorised administrator from an
/// approved order; the software supplies no defaults. Entries are never deleted: they are withdrawn or expire, so history keeps the authority that applied.
/// </summary>
public sealed class VerificationAuthority
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string ResponsibilityCode { get; set; }

    /// <summary>Null = every inspection type.</summary>
    public Guid? InspectionTypeId { get; set; }

    /// <summary>Null = every unit; otherwise the unit and its sub-units.</summary>
    public Guid? UnitId { get; set; }

    /// <summary>Null = any category; only meaningful for action-owner and verifier mappings.</summary>
    public string? CategoryCode { get; set; }

    /// <summary>Exactly one of role or appointment identifies who holds the responsibility.</summary>
    public Guid? RoleId { get; set; }

    public Guid? AppointmentId { get; set; }

    /// <summary>The appointment order / approval reference the entry was taken from (mandatory).</summary>
    public required string OrderReference { get; set; }

    public DateOnly EffectiveFrom { get; set; }

    public DateOnly? EffectiveTo { get; set; }

    public string StatusCode { get; set; } = VerificationAuthorityStatuses.Active;

    public string? WithdrawnReason { get; set; }

    public DateTime? WithdrawnAt { get; set; }

    public Guid RecordedByUserId { get; set; }

    public DateTime RecordedAt { get; set; }

    public long RowVersion { get; set; } = 1;
}
