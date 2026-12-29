namespace Inventory.Application.Modules.Inspections;

// ---- commands ---------------------------------------------------------------------------------------------------------------------

public sealed record CreateVerificationSchedule(
    Guid InspectionTypeId, string FrequencyCode, DateOnly StartDate, Guid UnitId, string ScopeText,
    Guid? ResponsibleAppointmentId, string AssignmentPolicyCode, Guid? TemplateId, int? LeadDays, string? AuthorityReference,
    Guid? InitialAuthorityUserId = null, Guid? InspectorUserId = null, Guid? ReviewerUserId = null);

/// <summary>The three assignments the coordinator makes together (all mandatory): documentation check, inspection, review.</summary>
public sealed record AssignTeam(Guid InitialAuthorityUserId, Guid InspectorUserId, Guid ReviewingAuthorityUserId);

/// <summary>Which of the three team members a reassignment replaces.</summary>
public static class TeamRoles
{
    public const string InitialAuthority = "INITIAL_AUTHORITY";
    public const string Inspector = "INSPECTOR";
    public const string Reviewer = "REVIEWER";

    public static IReadOnlyList<string> All { get; } = [InitialAuthority, Inspector, Reviewer];
}

/// <summary>Only the fields supplied change; a changed frequency re-anchors at the next due date so nothing already generated is lost or repeated.</summary>
public sealed record UpdateVerificationSchedule(
    string? FrequencyCode, string? ScopeText, Guid? ResponsibleAppointmentId, string? AssignmentPolicyCode, int? LeadDays, Guid? TemplateId, string Reason);

public sealed record RequestSpecialInspection(
    Guid InspectionTypeId, Guid UnitId, string Reason, string ScopeText, DateOnly RequestedDueDate, string OrderReference, string? PriorityCode);

public sealed record ResponseInput(Guid ResponseId, string? ResponseCode, string? Remarks);

public sealed record SaveObservation(
    Guid? ObservationId, Guid OccurrenceId, Guid? ResponseId, string? CategoryCode, string Description, string? SeverityCode,
    Guid? ActionOwnerUserId, DateOnly? TargetDate, string? EvidenceReference);

// ---- results and read models -----------------------------------------------------------------------------------------------------

public sealed record GenerationResult(int Created, int AutoAssigned, int Exceptions, int Escalated, int Skipped);

public sealed record VerTypeItem(Guid Id, string TypeCode, string Name, bool IsActive, IReadOnlyList<string> AuthorisedRoleCodes);

public sealed record VerScheduleItem(
    Guid Id, string ScheduleNumber, Guid InspectionTypeId, string TypeName, string FrequencyCode, Guid UnitId, string UnitName, string ScopeText,
    Guid? ResponsibleAppointmentId, string? ResponsibleAppointmentTitle, string AssignmentPolicyCode, DateOnly StartDate, DateOnly NextDueDate,
    int LeadDays, string StatusCode, string? AuthorityReference);

public sealed record VerOccurrenceItem(
    Guid Id, string OccurrenceNumber, string SourceCode, Guid InspectionTypeId, string TypeName, string? FrequencyCode, Guid UnitId, string UnitName,
    string ScopeText, DateOnly DueDate, string StatusCode, Guid? AssignedInspectorUserId, string? AssignedInspectorName, bool IsOverdue,
    int OpenObservations, string? PriorityCode, string NextAction,
    Guid? InitialAuthorityUserId = null, string? InitialAuthorityName = null, Guid? ReviewingAuthorityUserId = null, string? ReviewingAuthorityName = null,
    string? WaitingOnName = null);

public sealed record VerResponseItem(Guid Id, int ItemNo, string CategoryCode, string ItemText, bool IsMandatory, string? ResponseCode, string? Remarks, Guid? ObservationId, Guid? AnsweredByUserId = null, string? AnsweredByName = null);

public sealed record VerObservationItem(
    Guid Id, string ObservationNumber, Guid OccurrenceId, string OccurrenceNumber, Guid UnitId, string UnitName, string CategoryCode, string Description,
    string SeverityCode, Guid? ActionOwnerUserId, string? ActionOwnerName, DateOnly? TargetDate, string StatusCode, bool IsOverdue, string? EvidenceReference,
    string? ClosureRemarks, string? ClosureEvidenceReference, int ReopenCount, DateTime RecordedAt, DateTime? ClosedAt, Guid? ResponseId);

public sealed record VerEventItem(string EntityKind, Guid EntityId, string ActionCode, string? FromStatus, string? ToStatus, string? ActorName, string? Detail, DateTime At);

public sealed record VerExceptionItem(Guid Id, Guid UnitId, string UnitName, Guid? ScheduleId, string? ScheduleNumber, Guid? OccurrenceId, DateOnly DueDate, string Reason, string StatusCode, DateTime RaisedAt);

public sealed record VerOccurrenceDetail(
    VerOccurrenceItem Occurrence, string? Reason, string? OrderReference, Guid? TemplateId, string? TemplateName, int? TemplateVersion,
    string? SummaryRemarks, string? DecisionRemarks, string? ReviewerName, int ReassignmentCount, int SubmissionCount,
    DateTime? StartedAt, DateTime? SubmittedAt, DateTime? DecidedAt, DateTime? ClosedAt, long RowVersion,
    IReadOnlyList<VerResponseItem> Responses, IReadOnlyList<VerObservationItem> Observations, IReadOnlyList<VerEventItem> History,
    string? PreliminaryRemarks = null, DateTime? PreliminarySubmittedAt = null);

public sealed record RecordAuthority(
    string ResponsibilityCode, Guid? InspectionTypeId, Guid? UnitId, string? CategoryCode, Guid? RoleId, Guid? AppointmentId,
    string OrderReference, DateOnly EffectiveFrom, DateOnly? EffectiveTo);

public sealed record VerAuthorityItem(
    Guid Id, string ResponsibilityCode, Guid? InspectionTypeId, string? TypeName, Guid? UnitId, string? UnitName, string? CategoryCode,
    Guid? RoleId, string? RoleName, Guid? AppointmentId, string? AppointmentTitle, string OrderReference, DateOnly EffectiveFrom, DateOnly? EffectiveTo,
    string StatusCode, bool IsInForce, string? WithdrawnReason);

public sealed record VerCandidate(Guid UserId, string Username, string DisplayName);

/// <summary>The people who may hold a responsibility today, and - when that list is short or empty - the plain reason why.</summary>
public sealed record VerCandidateSet(IReadOnlyList<VerCandidate> Candidates, string? Note);

/// <summary>What generating a schedule from <c>StartDate</c> would create today, shown before anything is saved.</summary>
public sealed record VerSchedulePreview(int Count, int Overdue, int AlreadyExist, IReadOnlyList<DateOnly> DueDates);

/// <summary>An inspection that has come to the signed-in user, in the one stage vocabulary every portal shares.</summary>
public sealed record VerRequest(VerOccurrenceItem Item, string MyRole, string MyNext, bool CanActNow, DateTime Since);

/// <summary>An appointment that a schedule or an authority entry can name (shaped like the organization list so the desktop can reuse its row type).</summary>
public sealed record VerAppointment(Guid Id, Guid UnitId, string AppointmentCode, string Title, bool IsActive);

public sealed record VerPerson(Guid UserId, string Username, string DisplayName);

/// <summary>A block of authoritative records shown to the inspector on demand; <see cref="Note"/> explains a real limitation instead of inventing data.</summary>
public sealed record VerContextSection(string Key, string Title, string? Note, IReadOnlyList<string> Lines);

public sealed record VerContext(Guid OccurrenceId, IReadOnlyList<VerContextSection> Sections);

/// <summary>Counts for the overview; each is limited to what the caller may see.</summary>
public sealed record VerOverview(
    int AwaitingAssignment, int Assigned, int InProgress, int AwaitingReview, int Returned, int Overdue, int OpenObservations, int OverdueActions,
    int ActionsAwaitingVerification, int OpenExceptions, int ClosedLast90Days);

public sealed record VerReportRow(
    string OccurrenceNumber, string TypeName, string? FrequencyCode, string UnitName, DateOnly DueDate, string StatusCode, string? InspectorName,
    int Compliant, int NonCompliant, int NotApplicable, int Observations, int OpenObservations);

public sealed record VerReportQuery(
    Guid UnitId, Guid? InspectionTypeId, string? FrequencyCode, string? StatusCode, DateOnly? From, DateOnly? To, Guid? InspectorUserId, bool OpenObservationsOnly);

public sealed record VerOccurrenceQuery(
    Guid UnitId, string? View, string? StatusCode, Guid? InspectionTypeId, string? FrequencyCode, Guid? InspectorUserId, DateOnly? From, DateOnly? To, string? Search);

public sealed record VerObservationQuery(Guid? UnitId, string? View, string? Search);

/// <summary>Open inspection work as stored, before the caller's authority is applied (feeds <see cref="VerificationQueries.TasksAsync"/>).</summary>
public sealed record VerTaskOccurrence(
    Guid Id, string Number, Guid TypeId, string TypeName, Guid UnitId, string StatusCode, DateOnly DueDate, Guid? InspectorUserId, string? InspectorName,
    Guid? ReviewerUserId, string? ReviewerName, string? DecisionRemarks, int LiveObservations, DateTime Since,
    Guid? InitialAuthorityUserId = null, string? InitialAuthorityName = null, Guid? ReviewingAuthorityUserId = null, string? ReviewingAuthorityName = null, string? PreliminaryRemarks = null);

public sealed record VerTaskObservation(
    Guid Id, string Number, Guid OccurrenceId, string OccurrenceNumber, Guid TypeId, string TypeName, Guid UnitId, string CategoryCode, string Description, string StatusCode,
    Guid? OwnerUserId, Guid RecordedByUserId, DateOnly? TargetDate, DateTime Since, string OccurrenceStatus = "");

public sealed record VerTaskException(Guid Id, string Reference, Guid UnitId, string Reason, DateOnly DueDate, DateTime Since);

public sealed record VerTaskSource(IReadOnlyList<VerTaskOccurrence> Occurrences, IReadOnlyList<VerTaskObservation> Observations, IReadOnlyList<VerTaskException> Exceptions);

/// <summary>One thing waiting for the signed-in user (or, when <see cref="CanActNow"/> is false, something they handed on and can follow).</summary>
public sealed record VerTask(
    string Kind, string SubjectType, Guid SubjectId, string Reference, string ActionCode, Guid UnitId, bool CanActNow, DateTime Since,
    string Title, string StageCode, DateOnly? DueDate, string? Detail);
