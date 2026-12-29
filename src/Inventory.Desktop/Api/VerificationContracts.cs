namespace Inventory.Desktop.Api;

// Inspection & verification (mirror of the API's JSON). No rule lives here: the API enforces every one of them.
public sealed record VerTypeItem(Guid Id, string TypeCode, string Name, bool IsActive, IReadOnlyList<string> AuthorisedRoleCodes);

public sealed record VerScheduleItem(
    Guid Id, string ScheduleNumber, Guid InspectionTypeId, string TypeName, string FrequencyCode, Guid UnitId, string UnitName, string ScopeText,
    Guid? ResponsibleAppointmentId, string? ResponsibleAppointmentTitle, string AssignmentPolicyCode, DateOnly StartDate, DateOnly NextDueDate,
    int LeadDays, string StatusCode, string? AuthorityReference);

public sealed record VerOccurrenceItem(
    Guid Id, string OccurrenceNumber, string SourceCode, Guid InspectionTypeId, string TypeName, string? FrequencyCode, Guid UnitId, string UnitName,
    string ScopeText, DateOnly DueDate, string StatusCode, Guid? AssignedInspectorUserId, string? AssignedInspectorName, bool IsOverdue,
    int OpenObservations, string? PriorityCode, string NextAction);

public sealed record VerResponseItem(Guid Id, int ItemNo, string CategoryCode, string ItemText, bool IsMandatory, string? ResponseCode, string? Remarks, Guid? ObservationId);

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
    IReadOnlyList<VerResponseItem> Responses, IReadOnlyList<VerObservationItem> Observations, IReadOnlyList<VerEventItem> History);

public sealed record VerCandidate(Guid UserId, string Username, string DisplayName);

/// <summary>The people authorised today for one responsibility, with a note saying why the list is empty when it is.</summary>
public sealed record VerCandidateSet(IReadOnlyList<VerCandidate> Candidates, string? Note);

public sealed record VerPerson(Guid UserId, string Username, string DisplayName);

public sealed record VerContextSection(string Key, string Title, string? Note, IReadOnlyList<string> Lines);

public sealed record VerContext(Guid OccurrenceId, IReadOnlyList<VerContextSection> Sections);

public sealed record VerOverview(
    int AwaitingAssignment, int Assigned, int InProgress, int AwaitingReview, int Returned, int Overdue, int OpenObservations, int OverdueActions,
    int ActionsAwaitingVerification, int OpenExceptions, int ClosedLast90Days);

public sealed record VerReportRow(
    string OccurrenceNumber, string TypeName, string? FrequencyCode, string UnitName, DateOnly DueDate, string StatusCode, string? InspectorName,
    int Compliant, int NonCompliant, int NotApplicable, int Observations, int OpenObservations);

public sealed record VerGenerationResult(int Created, int AutoAssigned, int Exceptions, int Escalated, int Skipped);

public sealed record CreateVerSchedule(
    Guid InspectionTypeId, string FrequencyCode, DateOnly StartDate, Guid UnitId, string ScopeText,
    Guid? ResponsibleAppointmentId, string AssignmentPolicyCode, Guid? TemplateId, int? LeadDays, string? AuthorityReference);

public sealed record RequestVerSpecial(
    Guid InspectionTypeId, Guid UnitId, string Reason, string ScopeText, DateOnly RequestedDueDate, string OrderReference, string? PriorityCode);

public sealed record VerResponseInput(Guid ResponseId, string? ResponseCode, string? Remarks);

public sealed record SaveVerObservation(
    Guid? ObservationId, Guid OccurrenceId, Guid? ResponseId, string? CategoryCode, string Description, string? SeverityCode,
    Guid? ActionOwnerUserId, DateOnly? TargetDate, string? EvidenceReference);

public sealed record VerAuthorityItem(
    Guid Id, string ResponsibilityCode, Guid? InspectionTypeId, string? TypeName, Guid? UnitId, string? UnitName, string? CategoryCode,
    Guid? RoleId, string? RoleName, Guid? AppointmentId, string? AppointmentTitle, string OrderReference, DateOnly EffectiveFrom, DateOnly? EffectiveTo,
    string StatusCode, bool IsInForce, string? WithdrawnReason);

public sealed record RecordVerAuthority(
    string ResponsibilityCode, Guid? InspectionTypeId, Guid? UnitId, string? CategoryCode, Guid? RoleId, Guid? AppointmentId,
    string OrderReference, DateOnly EffectiveFrom, DateOnly? EffectiveTo);
