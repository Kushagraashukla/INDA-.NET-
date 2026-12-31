namespace Inventory.Desktop.Api;

// Client-side copies of the API's JSON contracts (camelCase on the wire). The client references no
// backend assembly (ADR-14 option A), so these records are kept in step with the API by the
// contract tests in Inventory.Desktop.Tests, which run this client against the real API.

public sealed record Page<T>(IReadOnlyList<T> Items, int Total, int Skip, int Take);

/// <summary>Query-string paging, sorting and filtering accepted by the API's list endpoints.</summary>
public sealed record ListQuery(
    int Skip = 0,
    int Take = 50,
    string? Sort = null,
    bool Desc = false,
    Guid? UnitId = null,
    string? Status = null,
    string? Kind = null,
    string? Search = null,
    DateTime? From = null,
    DateTime? To = null,
    Guid? UserId = null);

public sealed record IdResponse(Guid Id);

public sealed record CodeResponse(string Status);

// Session and setup
public sealed record LoginRequest(string Username, string Password);

public sealed record LoginResponse(Guid UserId, bool MustChangePassword, string? Token);

public sealed record DevAccount(string Username, string DisplayName);

public sealed record DevLoginRequest(string Username);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record SetupStatusResponse(bool SetupPending);

public sealed record InitialSetup(
    string SetupToken,
    string RootLevelCode,
    string RootLevelName,
    string RootUnitCode,
    string RootUnitName,
    string AdministratorUsername,
    string AdministratorDisplayName,
    string AdministratorPassword,
    DateOnly AccountingStartDate,
    DateOnly FirstPeriodEndDate);

public sealed record SetupCompleted(Guid AdministratorUserId, Guid RootUnitId, Guid PeriodId);

public sealed record HealthResponse(string Status);

// Identity
public sealed record UserListItem(Guid Id, string Username, string DisplayName, Guid? PersonId, string StatusCode, bool MustChangePassword, DateTime? LastLoginAt, DateTime? LockoutUntilAt);

public sealed record RoleListItem(Guid Id, string RoleCode, string Name, string? Description, bool IsSystem, bool IsActive, IReadOnlyList<string> Permissions, string? PortalCode = null);

public sealed record PermissionListItem(string PermissionCode, string ModuleCode, string Description);

public sealed record RoleGrantListItem(Guid Id, Guid UserId, Guid RoleId, string RoleCode, Guid ScopeUnitId, bool IncludeSubunits, DateOnly ValidFrom, DateOnly? ValidTo);

public sealed record CreateUser(string Username, string DisplayName, string InitialPassword, Guid? PersonId);

public sealed record CreateRole(string RoleCode, string Name, string? Description);

public sealed record GrantRole(Guid UserId, Guid RoleId, Guid ScopeUnitId, bool IncludeSubunits, DateOnly ValidFrom, DateOnly? ValidTo);

// Organization
public sealed record LevelTypeListItem(Guid Id, string LevelCode, string Name, int RankOrder, bool IsActive);

public sealed record UnitListItem(Guid Id, Guid? ParentUnitId, Guid LevelTypeId, string UnitCode, string Name, string? ShortName, bool IsActive);

public sealed record LocationListItem(Guid Id, string LocationCode, string Name, Guid? ResponsibleUnitId, bool IsActive);

public sealed record StoreListItem(Guid Id, string StoreCode, string Name, Guid UnitId, Guid LocationId, Guid? CustodianAppointmentId, bool IsActive);

public sealed record AppointmentListItem(Guid Id, Guid UnitId, string AppointmentCode, string Title, bool IsActive);

public sealed record CreateUnit(Guid LevelTypeId, Guid? ParentUnitId, string UnitCode, string Name, string? ShortName, string? NameLocal);

public sealed record CreateLocation(string LocationCode, string Name, string? Description, Guid? ResponsibleUnitId);

public sealed record CreateStore(string StoreCode, string Name, Guid UnitId, Guid LocationId, Guid? StoreTypeValueId, Guid? CustodianAppointmentId);

// Personnel
public sealed record PersonListItem(Guid Id, string PersonnelNumber, string FullName, Guid? RankValueId, string StatusCode, Guid? PostedUnitId, string? RegistrationStatus = null);

public sealed record RegisterPerson(string PersonnelNumber, string FullName, string? FullNameLocal, Guid? RankValueId, Guid? CategoryValueId, string? Remarks);

public sealed record StartPosting(Guid PersonId, Guid UnitId, string PostingTypeCode, DateOnly FromDate, string? Remarks);

// Catalogue and stock
public sealed record CategoryListItem(Guid Id, Guid? ParentCategoryId, string CategoryCode, string Name, int SortOrder, bool IsActive, string AssignmentModeCode = "EITHER");

public sealed record ItemTypeListItem(Guid Id, Guid CategoryId, string ItemCode, string Nomenclature, string TrackingModeCode, bool IsLotTracked, bool IsConsumable, bool IsControlled, bool IsActive, string SerialPolicyCode = "REQUIRED");

public sealed record SerializedItemRequest(Guid ItemTypeId, string SerialNumber, string? Remarks, Guid? ReceivingUnitId = null);

public sealed record CreateLot(Guid ItemTypeId, string LotNumber, DateOnly? ManufactureDate, DateOnly? ExpiryDate, string? Remarks, Guid? ReceivingUnitId = null);

public sealed record HoldingView(
    Guid HoldingId,
    Guid ItemTypeId,
    string ItemCode,
    string Nomenclature,
    string TrackingModeCode,
    Guid? SerializedItemId,
    string? SerialNumber,
    Guid? LotId,
    string? LotNumber,
    Guid OwnerUnitId,
    Guid StoreId,
    string PresenceCode,
    Guid? CustodianAppointmentId,
    Guid? CustodianPersonId,
    Guid? AssignedPersonId,
    Guid? AssignedTeamId,
    int Quantity,
    string? AssetId = null);

public sealed record StockPositionLine(Guid ItemTypeId, string ItemCode, string Nomenclature, string TrackingModeCode, int InStore, int OutOnDuty, int AwayForMaintenance, int Total, int IssuedToPeople = 0);

// Transactions
public sealed record DocumentListItem(Guid Id, string DocumentKindCode, string DocumentNumber, Guid UnitId, string StatusCode, DateTime EffectiveAt, Guid MakerUserId, DateTime? PostedAt, Guid? FromStoreId, Guid? ToStoreId, Guid? ReversesDocumentId, string? MakerName = null);

public sealed record DocumentLineItem(Guid Id, int LineNo, Guid ItemTypeId, Guid? SerializedItemId, Guid? LotId, int Quantity, Guid? PersonId, Guid? TeamId, Guid? RelatedLineId, int? QuantityReturned, int? QuantityExpended, int? CasesDeposited, string? LineRemarks);

public sealed record DocumentDetail(
    DocumentListItem Document, string? Remarks, string? SourceReference, string? AuthorityReference, Guid? ApprovalRequestId, IReadOnlyList<DocumentLineItem> Lines,
    string? PresenceCode = null, Guid? DispatchDocumentId = null, string? AcknowledgedByName = null, DateTime? AcknowledgedAt = null)
{
    /// <summary>A transfer that sent stock in transit, to be received at its destination store.</summary>
    public bool IsDispatch => Document.DocumentKindCode == "TRANSFER" && PresenceCode == "IN_TRANSIT";
}

public sealed record DocumentLineInput(
    Guid ItemTypeId,
    int Quantity,
    Guid? SerializedItemId = null,
    Guid? LotId = null,
    Guid? PersonId = null,
    Guid? TeamId = null,
    Guid? RelatedLineId = null,
    int? QuantityReturned = null,
    int? QuantityExpended = null,
    int? CasesDeposited = null,
    Guid? ReturnConditionValueId = null,
    string? LineRemarks = null);

public sealed record CreateDocument(
    string DocumentKindCode,
    Guid UnitId,
    DateTime EffectiveAt,
    IReadOnlyList<DocumentLineInput> Lines,
    Guid? FromStoreId = null,
    Guid? ToStoreId = null,
    Guid? OwnerUnitId = null,
    string? PresenceCode = null,
    Guid? ToCustodianAppointmentId = null,
    Guid? ToCustodianPersonId = null,
    Guid? CorrectsDocumentId = null,
    string? SourceReference = null,
    Guid? ResponsiblePersonId = null,
    string? AuthorityReference = null,
    string? Remarks = null);

public sealed record DocumentCreated(Guid DocumentId, string DocumentNumber);

public sealed record SubmissionResult(string StatusCode, Guid? ApprovalRequestId);

public sealed record ReasonRequest(string Reason);

public sealed record PeriodListItem(Guid Id, Guid UnitId, DateOnly StartDate, DateOnly EndDate, string StatusCode, DateTime? ClosedAt);

// Assignments
public sealed record AssignmentListItem(Guid Id, string AssignmentNumber, string AssignmentTypeCode, Guid? PersonId, Guid? TeamId, Guid UnitId, Guid IssueDocumentId, DateOnly StartDate, DateOnly? ExpectedEndDate, string StatusCode, string? HolderName = null);

public sealed record IssueOnAssignment(
    Guid UnitId,
    Guid FromStoreId,
    Guid? PersonId,
    Guid? TeamId,
    DateTime EffectiveAt,
    DateOnly StartDate,
    IReadOnlyList<DocumentLineInput> Lines,
    DateOnly? ExpectedEndDate = null,
    Guid? ResponsiblePersonId = null,
    Guid? OwnerUnitId = null,
    string? AuthorizationReference = null,
    string? SourceReference = null,
    string? Remarks = null);

public sealed record AssignmentCreated(Guid AssignmentId, string AssignmentNumber, Guid IssueDocumentId, string DocumentNumber);

public sealed record ReturnLineInput(Guid IssueLineId, int Quantity, Guid? ReturnConditionValueId = null, string? Remarks = null);

public sealed record ReturnRequest(DateTime EffectiveAt, IReadOnlyList<ReturnLineInput> Lines);

// Approvals
public sealed record ApprovalRequestListItem(Guid Id, string ActionCode, string SubjectType, Guid SubjectId, string SubjectReference, Guid ScopeUnitId, Guid MakerUserId, string StatusCode, DateTime SubmittedAt, DateTime? CompletedAt, string? MakerName = null, bool IsUrgent = false);

public sealed record DecisionRequest(bool Approve, string? Remarks, string? Decision = null);

// Maintenance
public sealed record InspectionListItem(Guid Id, string InspectionNumber, Guid InspectionTypeId, Guid UnitId, Guid? StoreId, DateTime InspectedAt, string StatusCode);

public sealed record DefectListItem(Guid Id, string DefectNumber, Guid SerializedItemId, string Description, DateTime DetectedAt, string SourceCode, Guid? CaseId, string StatusCode);

public sealed record CaseListItem(Guid Id, string CaseNumber, Guid SerializedItemId, DateTime OpenedAt, string StatusCode, DateTime? ClosedAt);

public sealed record ReportDefect(Guid SerializedItemId, string Description, DateTime DetectedAt, string SourceCode, Guid? SourceDocumentLineId = null, Guid? SourceInspectionItemId = null, Guid? DefectTypeValueId = null, Guid? ReportedByPersonId = null);

public sealed record OpenCaseRequest(Guid SerializedItemId, IReadOnlyList<Guid> DefectIds);

public sealed record CaseEntryRequest(DateTime EntryAt, Guid? PersonId, string EntryText);

public sealed record OutcomeRequest(string OutcomeRemarks);

public sealed record ProposeCondemnationRequest(Guid SerializedItemId, string Reason);

public sealed record RegisterPrivateArmRequest(Guid UnitId, Guid OwnerPersonId, string Description, string SerialNumber, string LicenceReference);

public sealed record StartFiringRequest(Guid UnitId, DateTime TrainingDate, string Purpose, string TrainingOrderReference);

public sealed record ProposeDocumentRequest(Guid UnitId, string DocumentCode, string Title, string CategoryCode, string Summary, DateTime IssuedOn, DateTime? ReviewDueOn);

public sealed record ReportLossRequest(Guid UnitId, Guid ItemTypeId, Guid? SerializedItemId, int Quantity, string KindCode, DateTime DiscoveredAt, string Circumstances);

// Reconciliation
public sealed record VerificationListItem(Guid Id, string VerificationNumber, Guid UnitId, Guid? StoreId, DateTime StartedAt, DateTime? CompletedAt, string StatusCode);

public sealed record DiscrepancyListItem(Guid Id, string DiscrepancyNumber, string DiscrepancyTypeCode, Guid UnitId, Guid? StoreId, Guid ItemTypeId, Guid? SerializedItemId, int QuantityDifference, DateTime DetectedAt, string StatusCode, string? ResolutionCode);

public sealed record VerificationRequest(Guid UnitId, Guid? StoreId, DateTime StartedAt, string? SourceReference, string? Remarks, bool IsAnnual = false, bool IsBlindCount = false);

public sealed record CountRequest(Guid ItemTypeId, Guid? SerializedItemId, Guid? LotId, int CountedQuantity, string? Remarks);

public sealed record NoteRequest(string NoteText);

public sealed record ResolutionRequest(string ResolutionCode, string Remarks, Guid? ResolutionDocumentId);

// Reports
public sealed record ReportListItem(
    Guid Id, string ReportCode, Guid UnitId, DateTime AsOfAt, string OutputFormatCode, DateTime GeneratedAt, Guid GeneratedByUserId,
    long LedgerWatermark, string FileName, string ContentSha256, Guid? SupersedesReportId);

public sealed record GenerateReport(string ReportCode, Guid UnitId, string OutputFormat, DateTime? AsOfAt = null, DateOnly? FromDate = null, DateOnly? ToDate = null, Guid? StoreId = null);

public sealed record ReportGenerated(Guid ReportId, string FileName, string ContentSha256, string ContentType);

public sealed record ReportDetails(ReportListItem Report, string? ParametersJson, bool AffectedByLaterEntries);

public sealed record RegenerateRequest(string? OutputFormat);

/// <summary>A downloaded file (report output).</summary>
public sealed record DownloadedFile(string FileName, string ContentType, byte[] Content);

// Administration
public sealed record SettingView(string Key, string Value, string ValueTypeCode, string? Description, bool IsSystem);

public sealed record LookupValueView(Guid Id, string ValueCode, string Name, string? NameLocal, int SortOrder, bool IsActive);

public sealed record LookupListView(string ListCode, string Name, bool IsSystem, IReadOnlyList<LookupValueView> Values);

public sealed record CreateLookupValue(string ListCode, string ValueCode, string Name, string? NameLocal, int SortOrder);

public sealed record AuditListItem(long EntryId, DateTime OccurredAt, Guid? ActorUserId, string ActorUsername, string ActionCode, string TableName, string RecordId, string ChangesJson, string? Reason);

public sealed record SecurityEventListItem(long EventId, DateTime OccurredAt, string EventTypeCode, Guid? UserId, string? Username, string? DetailsJson);

public sealed record BackupManifest(string FileName, string Kind, DateTime CreatedAt, string SchemaVersion, long SizeBytes, string Sha256, long LedgerWatermark, long AuditWatermark, string? InstallationId);

public sealed record BackupVerification(string FileName, bool IsValid, IReadOnlyList<string> Problems, BackupManifest? Manifest);

public sealed record RestoreRequest(string FileName, string ConfirmFileName);

// ---- Added with the desktop-support routes ----
/// <summary>One of the user's grants.</summary>
public sealed record ProfileGrant(
    string RoleCode, string RoleName, Guid ScopeUnitId, bool IncludeSubunits, DateOnly ValidFrom, DateOnly? ValidTo, IReadOnlyList<string> Permissions,
    Guid UserRoleId = default, string? PortalCode = null);

public sealed record SessionProfile(
    Guid UserId, string Username, string DisplayName, Guid? PersonId, bool MustChangePassword, IReadOnlyList<ProfileGrant> Grants);

public sealed record TeamListItem(Guid Id, Guid UnitId, string TeamCode, string Name, Guid? LeaderPersonId, bool IsActive);

public sealed record AssignmentLineView(Guid LineId, int LineNo, Guid ItemTypeId, Guid? SerializedItemId, Guid? LotId, int Issued, int Returned, int Outstanding, string? SerialNumber = null);

public sealed record InspectionTypeListItem(Guid Id, string TypeCode, string Name, string? NameLocal, int? FrequencyMonths, bool IsActive);

public sealed record ChecklistItemView(Guid Id, int ItemNo, string ParameterText, string? ParameterTextLocal, string ResponseTypeCode, bool IsMandatory);

public sealed record TemplateView(Guid Id, string TemplateCode, int VersionNo, Guid InspectionTypeId, Guid? ItemCategoryId, string Name, string StatusCode, DateOnly? EffectiveFrom, IReadOnlyList<ChecklistItemView> Items);

public sealed record ScheduleListItem(Guid Id, Guid InspectionTypeId, Guid UnitId, Guid? StoreId, Guid? ItemCategoryId, DateOnly NextDueDate, bool IsActive);

public sealed record InspectionResponseView(Guid ChecklistItemId, string? ResponseCode, string? ResponseText, string? Remarks);

public sealed record InspectionItemView(Guid Id, Guid? SerializedItemId, Guid? LotId, string ResultCode, string? Remarks, IReadOnlyList<InspectionResponseView> Responses);

public sealed record InspectionTrailStep(
    int StepNo,
    string Title,
    string State,
    string? ActorName,
    DateTime? OccurredAt,
    string? Detail);

public sealed record InspectionOverview(
    string UnitName,
    string InspectionTypeName,
    string? StoreName,
    string? TemplateName,
    DateOnly? ScheduleNextDueDate,
    DateTime CreatedAt,
    string RecordedByName,
    string? InspectorName,
    string? SupervisorName,
    string? SubmittedByName,
    DateTime? SubmittedAt,
    DateTime? ApprovalCompletedAt,
    string? ApprovalStatusCode,
    string? DecidedByName,
    IReadOnlyList<ApprovalStepView> ApprovalSteps,
    IReadOnlyList<ReviewActionListItem> Observations,
    IReadOnlyList<InspectionTrailStep> Steps);

public sealed record InspectionDetail(InspectionListItem Inspection, Guid? TemplateId, Guid? ScheduleId, Guid? InspectorPersonId, string? SourceReference, string? Remarks, Guid? ApprovalRequestId, IReadOnlyList<InspectionItemView> Items, InspectionOverview? Overview = null);

public sealed record CreateInspection(Guid InspectionTypeId, Guid UnitId, DateTime InspectedAt, Guid? TemplateId = null, Guid? ScheduleId = null, Guid? StoreId = null,
    Guid? InspectorPersonId = null, Guid? SupervisorPersonId = null, string? SourceReference = null, string? Remarks = null);

public sealed record ChecklistResponseInput(Guid ChecklistItemId, string? ResponseCode, string? ResponseText = null, string? Remarks = null);

public sealed record InspectionItemRequest(Guid? SerializedItemId, Guid? LotId, string ResultCode, IReadOnlyList<ChecklistResponseInput> Responses, string? Remarks);

public sealed record CountLineView(Guid Id, Guid ItemTypeId, Guid? SerializedItemId, Guid? LotId, int BookQuantity, int CountedQuantity, string? Remarks, int Difference, bool BookHidden = false);

public sealed record VerificationMemberView(Guid PersonId, string? MemberRole);

public sealed record VerificationDetail(
    VerificationListItem Verification,
    string? SourceReference,
    string? Remarks,
    IReadOnlyList<CountLineView> Counts,
    IReadOnlyList<VerificationMemberView> Members,
    bool IsAnnual = false,
    bool IsBlindCount = false,
    IReadOnlyList<DiscrepancyListItem>? Discrepancies = null);

public sealed record ApprovalRuleStepView(int StepNo, Guid? RequiredRoleId, string? RequiredRoleCode, Guid? RequiredAppointmentId, bool AllowPriorStepApprover, string StepActionCode = "APPROVE");

public sealed record ApprovalRuleListItem(Guid Id, string ActionCode, Guid? ScopeUnitId, bool IncludeSubunits, bool RequiresApproval, DateOnly EffectiveFrom, DateOnly? EffectiveTo, string? Remarks, IReadOnlyList<ApprovalRuleStepView> Steps);

public sealed record ApprovalStepInput(Guid? RequiredRoleId, Guid? RequiredAppointmentId, bool AllowPriorStepApprover = false);

public sealed record CreateApprovalRule(string ActionCode, Guid? ScopeUnitId, bool IncludeSubunits, bool RequiresApproval, DateOnly EffectiveFrom, IReadOnlyList<ApprovalStepInput> Steps, string? Remarks = null);

public sealed record ApprovalStepView(
    int StepNo, string? RequiredRoleCode, string? DecisionCode, string? DecidedByName, DateTime? DecidedAt, string? Remarks,
    string StepActionCode = "APPROVE", string? RequiredRoleName = null, string? PortalCode = null);

public sealed record ApprovalRequestDetail(ApprovalRequestListItem Request, IReadOnlyList<ApprovalStepView> Steps);

public sealed record CreateReversal(Guid OriginalDocumentId, DateTime EffectiveAt, string Reason);

public sealed record CreateItemCategory(string CategoryCode, string Name, string? NameLocal, Guid? ParentCategoryId, int SortOrder, string? AssignmentModeCode = null);

public sealed record CreateItemType(Guid CategoryId, string ItemCode, string Nomenclature, string? NomenclatureLocal, string? PartNumber, string TrackingModeCode,
    bool IsLotTracked, bool IsConsumable, bool RequiresCaseReturn, Guid UnitOfMeasureValueId, bool IsControlled);

// ---- Portals, demands, dispatch and workflow guidance ----
public sealed record DemandLineInput(Guid ItemTypeId, int Quantity, string? Remarks = null);

public sealed record CreateDemand(Guid UnitId, string Purpose, IReadOnlyList<DemandLineInput> Lines, DateOnly? RequiredBy = null, string? Remarks = null);

public sealed record UpdateDemand(string Purpose, IReadOnlyList<DemandLineInput> Lines, DateOnly? RequiredBy = null, string? Remarks = null);

public sealed record DemandCreated(Guid DemandId, string DemandNumber);

public sealed record DemandSubmitted(string StatusCode, Guid ApprovalRequestId);

public sealed record DemandListItem(
    Guid Id, string DemandNumber, Guid UnitId, string StatusCode, string Purpose, DateOnly? RequiredBy, DateTime CreatedAt, Guid MakerUserId,
    string? MakerName, DateTime? SubmittedAt, Guid? ApprovalRequestId, int LineCount, bool IsUrgent = false);

public sealed record DemandLineView(Guid Id, int LineNo, Guid ItemTypeId, string ItemCode, string ItemName, int Quantity, string? Remarks);

public sealed record DemandEventView(string EventCode, Guid ActorUserId, string? ActorName, DateTime OccurredAt, Guid? ApprovalRequestId, Guid? DocumentId, string? DocumentNumber, string? Remarks);

public sealed record DemandStageView(
    Guid ApprovalRequestId, int StepNo, string StepActionCode, string? RequiredRoleCode, string? RequiredRoleName, string? PortalCode,
    string? DecisionCode, string? DecidedByName, DateTime? DecidedAt, string? Remarks);

public sealed record DemandExternalView(string Reference, DateTime ForwardedAt, string? ForwardedByName, DateTime AuthorisedAt, bool IsSimulated);

public sealed record DemandDetail(
    DemandListItem Demand, string? Remarks, IReadOnlyList<DemandLineView> Lines, IReadOnlyList<DemandStageView> Stages, IReadOnlyList<DemandEventView> Events,
    DemandExternalView? External = null);

public sealed record DispatchLinkRequest(Guid DispatchDocumentId);

public sealed record CreateDispatchReceipt(Guid DispatchDocumentId, DateTime EffectiveAt, Guid? ToCustodianAppointmentId = null, Guid? ToCustodianPersonId = null, string? SourceReference = null, string? Remarks = null);

/// <summary>Next-step guidance computed by the API from the workflow state (codes; the client words them).</summary>
public sealed record WorkflowGuidance(
    string SubjectType, Guid SubjectId, string Reference, string StatusCode, string NextActionCode,
    int? StepNo, int? StepCount, string? StepActionCode, string? RequiredRoleCode, string? RequiredRoleName, string? PortalCode,
    bool CanActNow, bool Blocked, string? ReasonCode,
    int? LastStepNo, string? LastStepActionCode, string? LastDecisionCode, IReadOnlyList<Guid> RelatedDocumentIds)
{
    public IReadOnlyList<GuidanceStep> Steps { get; init; } = [];
}

public sealed record GuidanceStep(int No, string Code, string State, string? RoleName, string? PortalCode, string? ByName, DateTime? At);

public sealed record WorkTask(
    string Kind, string SubjectType, Guid SubjectId, string Reference, string ActionCode, string? StepActionCode, string? PortalCode,
    string? RequiredRoleCode, Guid ScopeUnitId, bool CanActNow, DateTime Since,
    string? Title = null, string? StageCode = null, DateOnly? DueDate = null, string? Detail = null, bool IsUrgent = false, string? WorkflowCode = null);

/// <summary>One record that went through a workflow and that the signed-in person made, decided or worked on ("All records").</summary>
public sealed record MyRecord(string WorkflowCode, string Number, string? Summary, string StatusCode, DateTime At, string SubjectType, Guid SubjectId, Guid UnitId, string MyRole);

public sealed record StepEligibility(bool CanDecideNow, string? Reason);

// ---- Soldiers and catalogue pictures ----
public sealed record CreateSoldier(
    Guid UnitId, string PersonnelNumber, string FullName, string? FullNameLocal = null, Guid? RankValueId = null, Guid? CategoryValueId = null, string? Remarks = null);

public sealed record UpdateSoldier(string FullName, string? FullNameLocal = null, Guid? RankValueId = null, Guid? CategoryValueId = null, string? Remarks = null);

public sealed record SoldierCreated(Guid PersonId, Guid? ApprovalRequestId);

public sealed record PostingView(Guid UnitId, string UnitName, string PostingTypeCode, DateOnly FromDate, DateOnly? ToDate);

public sealed record HeldItemView(Guid ItemTypeId, string ItemCode, string ItemName, string? SerialNumber, string? LotNumber, string PresenceCode, int Quantity);

public sealed record CustodyEventView(Guid DocumentId, string DocumentNumber, string DocumentKindCode, DateTime EffectiveAt, string ItemName, string? SerialNumber, int Quantity);

public sealed record PersonProfileView(
    Guid Id, string PersonnelNumber, string FullName, string? FullNameLocal, Guid? RankValueId, string StatusCode, string? Remarks, Guid? UnitId,
    string? RegistrationStatus, Guid? RegistrationRequestId, IReadOnlyList<PostingView> Postings, IReadOnlyList<HeldItemView> Holdings, IReadOnlyList<CustodyEventView> History);

public sealed record FiringListItem(Guid Id, string FiringNumber, Guid UnitId, DateTime TrainingDate, string Purpose, string AuthorityReference, string StatusCode, int? IssuedQuantity, int? ExpendedQuantity, int? ReturnedQuantity, Guid? PreInspectionId = null, Guid? PreCleaningId = null, Guid? PostInspectionId = null, Guid? PostCleaningId = null);

public sealed record LinkDocumentRequest(Guid DocumentId);

public sealed record CloseFiringRequest(Guid ReturnDocumentId, Guid PostInspectionId);

public sealed record PrivateArmListItem(Guid Id, string ArmNumber, Guid UnitId, string OwnerName, string Description, string SerialNumber, string StatusCode, bool IsDeposited);

public sealed record HandoverListItem(Guid Id, string HandoverNumber, Guid UnitId, string AppointmentTitle, string OutgoingName, string IncomingName, string StatusCode, DateTime InitiatedAt, Guid? VerificationId);

public sealed record HandoverDecisionRequest(string? Remarks);

public sealed record RecordObservationRequest(Guid UnitId, string Observation, string Risk, string CorrectiveAction, Guid? OwnerPersonId, DateOnly? DueDate, Guid? InspectionId);

public sealed record ReviewActionListItem(
    Guid Id,
    string ActionNumber,
    Guid UnitId,
    string ReviewMonth,
    string KindCode,
    string? Observation,
    string? Risk,
    string Decision,
    Guid OwnerPersonId,
    string OwnerName,
    DateOnly TargetDate,
    string StatusCode,
    string ObservationState,
    DateTime RecordedAt,
    string RecordedByName,
    DateTime? CompletedAt,
    string? CompletionRemarks,
    Guid? InspectionId,
    string? InspectionNumber,
    string? ReviewedByName,
    DateTime? ReviewedAt,
    int EvidenceCount,
    int ReopenCount,
    string? LastReopenReason,
    Guid RecordedByUserId = default);

public sealed record ObservationEvidenceItem(
    Guid Id,
    Guid ActionId,
    string FileName,
    string ContentType,
    long ByteLength,
    string ContentSha256,
    string? Remarks,
    Guid UploadedByUserId,
    DateTime UploadedAt);

public sealed record CompleteReviewActionRequest(string Remarks);

public sealed record ReopenObservationRequest(string Reason);

public sealed record UploadEvidenceRequest(string FileName, byte[] Content, string? Remarks);

public sealed record SopStarterResult(int InspectionTypesAdded, int ChecklistItemsAdded);

public sealed record OrderBoardRequest(Guid UnitId, string KindCode, string Purpose, string OrderReference, string? SubjectType, Guid? SubjectId);

public sealed record ClosureRemarksRequest(string Remarks);

public sealed record RecordReviewActionRequest(Guid UnitId, string ReviewMonth, string Decision, Guid OwnerPersonId, DateOnly TargetDate);
