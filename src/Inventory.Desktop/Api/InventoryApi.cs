using System.Text.Json;

namespace Inventory.Desktop.Api;

/// <summary>
/// Typed access to every API route the client uses (see docs/design/API_UI_MAPPING.md). One method
/// per route; no business rule is re-implemented here — the API enforces all of them.
/// </summary>
public sealed class InventoryApi(ApiClient client)
{
    private static string Id(Guid id) => id.ToString("D");

    // ---- Health, setup and session ----
    public Task<HealthResponse> HealthAsync(CancellationToken ct) => client.GetAsync<HealthResponse>("api/health", ct);

    public Task<SetupStatusResponse> SetupStatusAsync(CancellationToken ct) => client.GetAsync<SetupStatusResponse>("api/setup", ct);

    public Task<SetupCompleted> SetUpAsync(InitialSetup command, CancellationToken ct) => client.PostAsync<SetupCompleted>("api/setup", command, ct);

    public Task<LoginResponse> SignInAsync(string username, string password, CancellationToken ct) =>
        client.PostAsync<LoginResponse>("api/session", new LoginRequest(username, password), ct);

    // Testing only: exist only when the API runs in Development with Dev:QuickLogin on (otherwise 404).
    public Task<List<DevAccount>> DevAccountsAsync(CancellationToken ct) => client.GetAsync<List<DevAccount>>("api/dev/accounts", ct);

    public Task<LoginResponse> DevSignInAsync(string username, CancellationToken ct) =>
        client.PostAsync<LoginResponse>("api/dev/session", new DevLoginRequest(username), ct);

    public Task SignOutAsync(CancellationToken ct) => client.DeleteAsync("api/session", ct);

    public Task ChangePasswordAsync(string currentPassword, string newPassword, CancellationToken ct) =>
        client.PostAsync("api/session/password", new ChangePasswordRequest(currentPassword, newPassword), ct);

    // ---- Identity ----
    public Task<Page<UserListItem>> UsersAsync(ListQuery q, CancellationToken ct) => client.GetAsync<Page<UserListItem>>(ApiClient.WithQuery("api/users", q), ct);

    public Task<IdResponse> CreateUserAsync(CreateUser command, CancellationToken ct) => client.PostAsync<IdResponse>("api/users", command, ct);

    public Task ResetPasswordAsync(Guid userId, string temporaryPassword, CancellationToken ct) =>
        client.PostAsync($"api/users/{Id(userId)}/password-reset", new { temporaryPassword }, ct);

    public Task SetUserStatusAsync(Guid userId, string statusCode, CancellationToken ct) =>
        client.PutAsync($"api/users/{Id(userId)}/status", new { statusCode }, ct);

    public Task<IReadOnlyList<RoleGrantListItem>> RoleGrantsAsync(Guid userId, CancellationToken ct) =>
        client.GetAsync<IReadOnlyList<RoleGrantListItem>>($"api/users/{Id(userId)}/grants", ct);

    public Task<Page<RoleListItem>> RolesAsync(ListQuery q, CancellationToken ct) => client.GetAsync<Page<RoleListItem>>(ApiClient.WithQuery("api/roles", q), ct);

    public Task<IdResponse> CreateRoleAsync(CreateRole command, CancellationToken ct) => client.PostAsync<IdResponse>("api/roles", command, ct);

    public Task GrantPermissionAsync(Guid roleId, string permissionCode, CancellationToken ct) =>
        client.PostAsync($"api/roles/{Id(roleId)}/permissions", new { permissionCode }, ct);

    public Task RevokePermissionAsync(Guid roleId, string permissionCode, CancellationToken ct) =>
        client.DeleteAsync($"api/roles/{Id(roleId)}/permissions/{Uri.EscapeDataString(permissionCode)}", ct);

    public Task<IReadOnlyList<PermissionListItem>> PermissionsAsync(CancellationToken ct) => client.GetAsync<IReadOnlyList<PermissionListItem>>("api/permissions", ct);

    public Task<IdResponse> GrantRoleAsync(GrantRole command, CancellationToken ct) => client.PostAsync<IdResponse>("api/role-grants", command, ct);

    public Task EndRoleGrantAsync(Guid grantId, DateOnly date, CancellationToken ct) => client.PostAsync($"api/role-grants/{Id(grantId)}/end", new { date }, ct);

    // ---- Organization ----
    public Task<IReadOnlyList<LevelTypeListItem>> LevelTypesAsync(CancellationToken ct) => client.GetAsync<IReadOnlyList<LevelTypeListItem>>("api/organization/level-types", ct);

    public Task<IReadOnlyList<UnitListItem>> UnitsAsync(CancellationToken ct) => client.GetAsync<IReadOnlyList<UnitListItem>>("api/organization/units", ct);

    public Task<IdResponse> CreateUnitAsync(CreateUnit command, CancellationToken ct) => client.PostAsync<IdResponse>("api/organization/units", command, ct);

    public Task<IReadOnlyList<LocationListItem>> LocationsAsync(CancellationToken ct) => client.GetAsync<IReadOnlyList<LocationListItem>>("api/organization/locations", ct);

    public Task<IdResponse> CreateLocationAsync(CreateLocation command, CancellationToken ct) => client.PostAsync<IdResponse>("api/organization/locations", command, ct);

    public Task<Page<StoreListItem>> StoresAsync(ListQuery q, CancellationToken ct) => client.GetAsync<Page<StoreListItem>>(ApiClient.WithQuery("api/organization/stores", q), ct);

    public Task<IdResponse> CreateStoreAsync(CreateStore command, CancellationToken ct) => client.PostAsync<IdResponse>("api/organization/stores", command, ct);

    public Task<Page<AppointmentListItem>> AppointmentsAsync(ListQuery q, CancellationToken ct) =>
        client.GetAsync<Page<AppointmentListItem>>(ApiClient.WithQuery("api/organization/appointments", q), ct);

    // ---- Personnel ----
    public Task<Page<PersonListItem>> PersonnelAsync(ListQuery q, CancellationToken ct) => client.GetAsync<Page<PersonListItem>>(ApiClient.WithQuery("api/personnel", q), ct);

    public Task<IdResponse> RegisterPersonAsync(RegisterPerson command, CancellationToken ct) => client.PostAsync<IdResponse>("api/personnel", command, ct);

    public Task<IdResponse> StartPostingAsync(StartPosting command, CancellationToken ct) => client.PostAsync<IdResponse>("api/personnel/postings", command, ct);

    // ---- Catalogue and stock ----
    public Task<IReadOnlyList<CategoryListItem>> CategoriesAsync(CancellationToken ct) => client.GetAsync<IReadOnlyList<CategoryListItem>>("api/catalogue/categories", ct);

    public Task<Page<ItemTypeListItem>> ItemTypesAsync(ListQuery q, CancellationToken ct) => client.GetAsync<Page<ItemTypeListItem>>(ApiClient.WithQuery("api/catalogue/item-types", q), ct);

    public Task<IdResponse> RegisterSerializedItemAsync(SerializedItemRequest request, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<IdResponse>("api/catalogue/serialized-items", request, ct, idempotencyKey);

    public Task<IdResponse> CreateLotAsync(CreateLot command, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<IdResponse>("api/catalogue/lots", command, ct, idempotencyKey);

    public Task<IReadOnlyList<HoldingView>> StoreHoldingsAsync(Guid storeId, CancellationToken ct) =>
        client.GetAsync<IReadOnlyList<HoldingView>>($"api/stock/stores/{Id(storeId)}/holdings", ct);

    public Task<IReadOnlyList<StockPositionLine>> StoreStockPositionAsync(Guid storeId, CancellationToken ct) =>
        client.GetAsync<IReadOnlyList<StockPositionLine>>($"api/stock/stores/{Id(storeId)}/position", ct);

    public Task<IReadOnlyList<StockPositionLine>> OwnedStockPositionAsync(Guid unitId, CancellationToken ct) =>
        client.GetAsync<IReadOnlyList<StockPositionLine>>($"api/stock/units/{Id(unitId)}/position", ct);

    // ---- Transaction documents ----
    public Task<Page<DocumentListItem>> DocumentsAsync(ListQuery q, CancellationToken ct) => client.GetAsync<Page<DocumentListItem>>(ApiClient.WithQuery("api/documents", q), ct);

    public Task<DocumentDetail> DocumentAsync(Guid id, CancellationToken ct) => client.GetAsync<DocumentDetail>($"api/documents/{Id(id)}", ct);

    public Task<DocumentCreated> CreateDocumentAsync(CreateDocument command, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<DocumentCreated>("api/documents", command, ct, idempotencyKey);

    public Task<SubmissionResult> SubmitDocumentAsync(Guid id, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<SubmissionResult>($"api/documents/{Id(id)}/submit", null, ct, idempotencyKey);

    public Task ReviseDocumentAsync(Guid id, CancellationToken ct) => client.PostAsync($"api/documents/{Id(id)}/revise", null, ct);

    public Task CancelDocumentAsync(Guid id, string reason, CancellationToken ct) => client.PostAsync($"api/documents/{Id(id)}/cancel", new ReasonRequest(reason), ct);

    public Task<Page<PeriodListItem>> PeriodsAsync(ListQuery q, CancellationToken ct) => client.GetAsync<Page<PeriodListItem>>(ApiClient.WithQuery("api/periods", q), ct);

    // ---- Assignments and approvals ----
    public Task<Page<AssignmentListItem>> AssignmentsAsync(ListQuery q, CancellationToken ct) => client.GetAsync<Page<AssignmentListItem>>(ApiClient.WithQuery("api/assignments", q), ct);

    public Task<AssignmentCreated> IssueAsync(IssueOnAssignment command, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<AssignmentCreated>("api/assignments", command, ct, idempotencyKey);

    public Task<DocumentCreated> CreateReturnAsync(Guid assignmentId, ReturnRequest request, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<DocumentCreated>($"api/assignments/{Id(assignmentId)}/returns", request, ct, idempotencyKey);

    public Task<Page<ApprovalRequestListItem>> ApprovalsAsync(ListQuery q, CancellationToken ct) =>
        client.GetAsync<Page<ApprovalRequestListItem>>(ApiClient.WithQuery("api/approvals", q), ct);

    public Task<IReadOnlyList<Guid>> EligibleApproversAsync(Guid requestId, CancellationToken ct) =>
        client.GetAsync<IReadOnlyList<Guid>>($"api/approvals/{Id(requestId)}/eligible-approvers", ct);

    public Task<CodeResponse> DecideAsync(Guid requestId, bool approve, string? remarks, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<CodeResponse>($"api/approvals/{Id(requestId)}/decision", new DecisionRequest(approve, remarks), ct, idempotencyKey);

    // ---- Maintenance ----
    public Task<Page<InspectionListItem>> InspectionsAsync(ListQuery q, CancellationToken ct) =>
        client.GetAsync<Page<InspectionListItem>>(ApiClient.WithQuery("api/maintenance/inspections", q), ct);

    public Task<Page<DefectListItem>> DefectsAsync(ListQuery q, CancellationToken ct) => client.GetAsync<Page<DefectListItem>>(ApiClient.WithQuery("api/maintenance/defects", q), ct);

    public Task<IdResponse> ReportDefectAsync(ReportDefect command, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<IdResponse>("api/maintenance/defects", command, ct, idempotencyKey);

    public Task<Page<CaseListItem>> CasesAsync(ListQuery q, CancellationToken ct) => client.GetAsync<Page<CaseListItem>>(ApiClient.WithQuery("api/maintenance/cases", q), ct);

    public Task<IdResponse> OpenCaseAsync(OpenCaseRequest request, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<IdResponse>("api/maintenance/cases", request, ct, idempotencyKey);

    public Task AddCaseEntryAsync(Guid caseId, CaseEntryRequest request, CancellationToken ct) => client.PostAsync($"api/maintenance/cases/{Id(caseId)}/entries", request, ct);

    public Task<IdResponse> ProposeCondemnationAsync(Guid serializedItemId, string reason, CancellationToken ct) =>
        client.PostAsync<IdResponse>("api/maintenance/condemnations", new ProposeCondemnationRequest(serializedItemId, reason), ct);

    public Task<IdResponse> RequestReturnToServiceAsync(Guid caseId, string remarks, CancellationToken ct) =>
        client.PostAsync<IdResponse>($"api/maintenance/cases/{Id(caseId)}/return-to-service", new OutcomeRequest(remarks), ct);

    public Task CloseNotRectifiableAsync(Guid caseId, string remarks, CancellationToken ct) =>
        client.PostAsync($"api/maintenance/cases/{Id(caseId)}/close-not-rectifiable", new OutcomeRequest(remarks), ct);

    // ---- Reconciliation ----
    public Task<IdResponse> RegisterPrivateArmAsync(RegisterPrivateArmRequest request, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<IdResponse>("api/reconciliation/private-arms", request, ct, idempotencyKey);

    public Task<IdResponse> StartFiringAsync(StartFiringRequest request, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<IdResponse>("api/maintenance/firings", request, ct, idempotencyKey);

    public Task<IdResponse> ProposeDocumentAsync(ProposeDocumentRequest request, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<IdResponse>("api/reconciliation/documents", request, ct, idempotencyKey);

    public Task<IdResponse> ReportLossAsync(ReportLossRequest request, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<IdResponse>("api/reconciliation/loss-reports", request, ct, idempotencyKey);

    public Task<IdResponse> RecordReviewActionAsync(RecordReviewActionRequest request, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<IdResponse>("api/reconciliation/review-actions", request, ct, idempotencyKey);

    public Task<IdResponse> RecordObservationAsync(RecordObservationRequest request, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<IdResponse>("api/reconciliation/observations", request, ct, idempotencyKey);

    public Task<SopStarterResult> LoadSopStarterAsync(CancellationToken ct) =>
        client.PostAsync<SopStarterResult>("api/maintenance/sop-starter", null, ct);

    public Task<IdResponse> OrderBoardAsync(OrderBoardRequest request, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<IdResponse>("api/reconciliation/boards", request, ct, idempotencyKey);

    public Task ReconcileDocumentAsync(Guid documentId, ClosureRemarksRequest request, CancellationToken ct) =>
        client.PostAsync($"api/reconciliation/document-closures/{documentId}/reconcile", request, ct);

    public Task CloseDocumentAsync(Guid documentId, ClosureRemarksRequest request, CancellationToken ct) =>
        client.PostAsync($"api/reconciliation/document-closures/{documentId}/close", request, ct);

    public Task<Page<FiringListItem>> FiringsAsync(ListQuery q, CancellationToken ct) =>
        client.GetAsync<Page<FiringListItem>>(ApiClient.WithQuery("api/maintenance/firings", q), ct);

    public Task LinkFiringPreInspectionAsync(Guid id, Guid inspectionId, CancellationToken ct) =>
        client.PostAsync($"api/maintenance/firings/{id}/pre-inspection", new LinkDocumentRequest(inspectionId), ct);

    public Task LinkFiringIssueAsync(Guid id, Guid documentId, CancellationToken ct) =>
        client.PostAsync($"api/maintenance/firings/{id}/issue", new LinkDocumentRequest(documentId), ct);

    public Task<CodeResponse> CloseFiringAsync(Guid id, Guid returnDocumentId, Guid postInspectionId, CancellationToken ct) =>
        client.PostAsync<CodeResponse>($"api/maintenance/firings/{id}/close", new CloseFiringRequest(returnDocumentId, postInspectionId), ct);

    public Task<Page<PrivateArmListItem>> PrivateArmsAsync(ListQuery q, CancellationToken ct) =>
        client.GetAsync<Page<PrivateArmListItem>>(ApiClient.WithQuery("api/reconciliation/private-arms", q), ct);

    public Task<Page<HandoverListItem>> HandoversAsync(ListQuery q, CancellationToken ct) =>
        client.GetAsync<Page<HandoverListItem>>(ApiClient.WithQuery("api/reconciliation/handovers", q), ct);

    public Task DepositPrivateArmAsync(Guid id, string? remarks, CancellationToken ct) =>
        client.PostAsync($"api/reconciliation/private-arms/{id}/deposit", new HandoverDecisionRequest(remarks), ct);

    public Task WithdrawPrivateArmAsync(Guid id, string? remarks, CancellationToken ct) =>
        client.PostAsync($"api/reconciliation/private-arms/{id}/withdraw", new HandoverDecisionRequest(remarks), ct);

    public Task LinkHandoverVerificationAsync(Guid id, Guid verificationId, CancellationToken ct) =>
        client.PostAsync($"api/reconciliation/handovers/{id}/verification", new LinkDocumentRequest(verificationId), ct);

    public Task AttachAppointmentRoleAsync(Guid appointmentId, Guid roleId, CancellationToken ct) =>
        client.PostAsync($"api/reconciliation/appointments/{appointmentId}/roles/{roleId}", null, ct);

    public Task DetachAppointmentRoleAsync(Guid appointmentId, Guid roleId, CancellationToken ct) =>
        client.DeleteAsync($"api/reconciliation/appointments/{appointmentId}/roles/{roleId}", ct);

    public Task AcceptHandoverAsync(Guid id, string? remarks, CancellationToken ct) =>
        client.PostAsync($"api/reconciliation/handovers/{id}/accept", new HandoverDecisionRequest(remarks), ct);

    public Task DisputeHandoverAsync(Guid id, string remarks, CancellationToken ct) =>
        client.PostAsync($"api/reconciliation/handovers/{id}/dispute", new HandoverDecisionRequest(remarks), ct);

    public Task<Page<VerificationListItem>> VerificationsAsync(ListQuery q, CancellationToken ct) =>
        client.GetAsync<Page<VerificationListItem>>(ApiClient.WithQuery("api/reconciliation/verifications", q), ct);

    public Task<Page<DiscrepancyListItem>> DiscrepanciesAsync(ListQuery q, CancellationToken ct) =>
        client.GetAsync<Page<DiscrepancyListItem>>(ApiClient.WithQuery("api/reconciliation/discrepancies", q), ct);

    public Task AddDiscrepancyNoteAsync(Guid discrepancyId, string text, CancellationToken ct) =>
        client.PostAsync($"api/reconciliation/discrepancies/{Id(discrepancyId)}/notes", new NoteRequest(text), ct);

    public Task<CodeResponse> ProposeResolutionAsync(Guid discrepancyId, ResolutionRequest request, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<CodeResponse>($"api/reconciliation/discrepancies/{Id(discrepancyId)}/resolution", request, ct, idempotencyKey);

    // ---- Reports ----
    public Task<Page<ReportListItem>> ReportsAsync(ListQuery q, CancellationToken ct) => client.GetAsync<Page<ReportListItem>>(ApiClient.WithQuery("api/reports", q), ct);

    public Task<ReportGenerated> GenerateReportAsync(GenerateReport command, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<ReportGenerated>("api/reports", command, ct, idempotencyKey);

    public Task<ReportDetails> ReportAsync(Guid id, CancellationToken ct) => client.GetAsync<ReportDetails>($"api/reports/{Id(id)}", ct);

    public Task<ReportGenerated> RegenerateReportAsync(Guid id, string? outputFormat, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<ReportGenerated>($"api/reports/{Id(id)}/regenerate", new RegenerateRequest(outputFormat), ct, idempotencyKey);

    public Task<DownloadedFile> DownloadReportAsync(Guid id, CancellationToken ct) => client.DownloadAsync($"api/reports/{Id(id)}/file", ct);

    // ---- Session profile and detail routes ----
    public Task<SessionProfile> MeAsync(CancellationToken ct) => client.GetAsync<SessionProfile>("api/session/me", ct);

    // ---- Permanent issue (W1), HAV portal, issue desk, Ammunition Custodian portal ----
    public Task<HavDashboard> HavDashboardAsync(Guid unitId, CancellationToken ct) => client.GetAsync<HavDashboard>($"api/portals/hav?unitId={Id(unitId)}", ct);

    public Task<IssueDesk> IssueDeskAsync(Guid unitId, CancellationToken ct) => client.GetAsync<IssueDesk>($"api/portals/issue-desk?unitId={Id(unitId)}", ct);

    public Task<AmmunitionPortal> AmmunitionPortalAsync(Guid unitId, CancellationToken ct) => client.GetAsync<AmmunitionPortal>($"api/portals/ammunition?unitId={Id(unitId)}", ct);

    // ---- Ammunition Accounts (W8) ----
    public Task<IReadOnlyList<AmmTypeItem>> AmmTypesAsync(CancellationToken ct) => client.GetAsync<IReadOnlyList<AmmTypeItem>>("api/ammunition/types", ct);

    public Task<AmmOverview> AmmOverviewAsync(Guid unitId, CancellationToken ct) => client.GetAsync<AmmOverview>($"api/ammunition/overview?unitId={Id(unitId)}", ct);

    public Task<IReadOnlyList<AmmPerson>> AmmReceivingAuthoritiesAsync(Guid unitId, CancellationToken ct) =>
        client.GetAsync<IReadOnlyList<AmmPerson>>($"api/ammunition/receiving-authorities?unitId={Id(unitId)}", ct);

    public Task<IReadOnlyList<AmmRequirementItem>> AmmRequirementsAsync(Guid unitId, CancellationToken ct) =>
        client.GetAsync<IReadOnlyList<AmmRequirementItem>>($"api/ammunition/requirements?unitId={Id(unitId)}", ct);

    public Task<AmmRequirementDetail> AmmRequirementAsync(Guid id, CancellationToken ct) => client.GetAsync<AmmRequirementDetail>($"api/ammunition/requirements/{Id(id)}", ct);

    public Task<IdResponse> AmmSubmitRequirementAsync(AmmSubmitRequirement command, CancellationToken ct) => client.PostAsync<IdResponse>("api/ammunition/requirements", command, ct);

    public Task AmmResubmitRequirementAsync(Guid id, AmmSubmitRequirement command, CancellationToken ct) => client.PostAsync($"api/ammunition/requirements/{Id(id)}/resubmit", command, ct);

    public Task AmmCancelRequirementAsync(Guid id, string reason, CancellationToken ct) => client.PostAsync($"api/ammunition/requirements/{Id(id)}/cancel", new { reason }, ct);

    public Task AmmApproveAsync(Guid id, string? remarks, CancellationToken ct) => client.PostAsync($"api/ammunition/requirements/{Id(id)}/approve", new { remarks }, ct);

    public Task AmmReturnAsync(Guid id, string reason, CancellationToken ct) => client.PostAsync($"api/ammunition/requirements/{Id(id)}/return", new { reason }, ct);

    public Task<IdResponse> AmmIssueAsync(AmmIssueRounds command, CancellationToken ct) => client.PostAsync<IdResponse>("api/ammunition/issue", command, ct);

    public Task AmmAcknowledgeAsync(Guid id, int quantityReceived, string? remarks, IReadOnlyList<AmmDocumentInput>? documents, CancellationToken ct) =>
        client.PostAsync($"api/ammunition/requirements/{Id(id)}/acknowledge", new { quantityReceived, remarks, documents }, ct);

    public Task AmmPostActivityAsync(AmmPostActivity command, CancellationToken ct) => client.PostAsync("api/ammunition/post-activity", command, ct);

    public Task<IReadOnlyList<AmmAccountItem>> AmmAccountsAsync(Guid unitId, CancellationToken ct) =>
        client.GetAsync<IReadOnlyList<AmmAccountItem>>($"api/ammunition/accounts?unitId={Id(unitId)}", ct);

    public Task<AmmAccountDetail> AmmAccountAsync(Guid id, CancellationToken ct) => client.GetAsync<AmmAccountDetail>($"api/ammunition/accounts/{Id(id)}", ct);

    public Task<IdResponse> AmmCreateAccountAsync(Guid unitId, Guid itemTypeId, string? lotReference, CancellationToken ct) =>
        client.PostAsync<IdResponse>("api/ammunition/accounts", new { unitId, itemTypeId, lotReference }, ct);

    public Task<IdResponse> AmmReceiptAsync(AmmRecordReceipt command, CancellationToken ct) => client.PostAsync<IdResponse>("api/ammunition/receipts", command, ct);

    public Task<AmmReferenceResponse> AmmTransferAsync(AmmRecordTransfer command, CancellationToken ct) => client.PostAsync<AmmReferenceResponse>("api/ammunition/transfers", command, ct);

    public Task<IReadOnlyList<AmmReconciliationItem>> AmmReconciliationsAsync(Guid unitId, CancellationToken ct) =>
        client.GetAsync<IReadOnlyList<AmmReconciliationItem>>($"api/ammunition/reconciliations?unitId={Id(unitId)}", ct);

    public Task<AmmReconciliationDetail> AmmReconciliationAsync(Guid id, CancellationToken ct) => client.GetAsync<AmmReconciliationDetail>($"api/ammunition/reconciliations/{Id(id)}", ct);

    public Task<IdResponse> AmmDeclareBalanceAsync(AmmDeclareBalance command, CancellationToken ct) => client.PostAsync<IdResponse>("api/ammunition/reconciliations", command, ct);

    public Task<AmmStatusResponse> AmmCompareAsync(Guid id, string? remarks, CancellationToken ct) => client.PostAsync<AmmStatusResponse>($"api/ammunition/reconciliations/{Id(id)}/compare", new { remarks }, ct);

    public Task<AmmStatusResponse> AmmCheckAsync(Guid id, int checkedBalance, string? remarks, CancellationToken ct) =>
        client.PostAsync<AmmStatusResponse>($"api/ammunition/reconciliations/{Id(id)}/check", new { checkedBalance, remarks }, ct);

    /// <summary>One of the three printable documents: <c>voucher</c> and <c>expenditure</c> by requirement id, <c>balance</c> by account id.</summary>
    public Task<DownloadedFile> AmmDocumentAsync(string kind, Guid id, CancellationToken ct) => client.DownloadAsync($"api/ammunition/documents/{Uri.EscapeDataString(kind)}/{Id(id)}", ct);

    public Task<SoldierSummary> SoldierSummaryAsync(Guid personId, CancellationToken ct) => client.GetAsync<SoldierSummary>($"api/soldiers/{Id(personId)}/summary", ct);

    public Task<IReadOnlyList<SoldierListItem>> PermanentIssueSoldiersAsync(Guid unitId, string? search, CancellationToken ct) =>
        client.GetAsync<IReadOnlyList<SoldierListItem>>($"api/permanent-issues/soldiers?unitId={Id(unitId)}&take=100" + (string.IsNullOrWhiteSpace(search) ? string.Empty : $"&search={Uri.EscapeDataString(search.Trim())}"), ct);

    public Task<IReadOnlyList<PermanentIssueListItem>> PermanentIssuesAsync(Guid unitId, CancellationToken ct) =>
        client.GetAsync<IReadOnlyList<PermanentIssueListItem>>($"api/permanent-issues?unitId={Id(unitId)}&take=200", ct);

    public Task<PermanentIssueDetail> PermanentIssueAsync(Guid demandId, CancellationToken ct) => client.GetAsync<PermanentIssueDetail>($"api/permanent-issues/{Id(demandId)}", ct);

    public Task<IReadOnlyList<ReservableSerial>> ReservableSerialsAsync(Guid demandId, CancellationToken ct) =>
        client.GetAsync<IReadOnlyList<ReservableSerial>>($"api/permanent-issues/{Id(demandId)}/reservable-serials", ct);

    public Task<PermanentIssueCreated> CreatePermanentIssueAsync(CreatePermanentIssue command, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<PermanentIssueCreated>("api/permanent-issues", command, ct, idempotencyKey);

    public Task<DemandSubmitted> SubmitPermanentIssueAsync(Guid demandId, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<DemandSubmitted>($"api/permanent-issues/{Id(demandId)}/submit", null, ct, idempotencyKey);

    public Task UpdatePermanentIssueAsync(Guid demandId, UpdatePermanentIssue command, CancellationToken ct) => client.PutAsync($"api/permanent-issues/{Id(demandId)}", command, ct);

    public Task CancelPermanentIssueAsync(Guid demandId, string reason, CancellationToken ct) => client.PostAsync($"api/permanent-issues/{Id(demandId)}/cancel", new ReasonRequest(reason), ct);

    public Task ReserveSerialAsync(Guid demandId, Guid serialId, CancellationToken ct) => client.PostAsync($"api/permanent-issues/{Id(demandId)}/reserve", new ReserveSerialRequest(serialId), ct);

    public Task MarkUrgentAsync(Guid demandId, string? remarks, CancellationToken ct) => client.PostAsync($"api/permanent-issues/{Id(demandId)}/urgent", new HandoverStepRequest(remarks), ct);

    public Task<DownloadedFile> PermanentIssueDocumentAsync(Guid demandId, string kind, CancellationToken ct) => client.DownloadAsync($"api/permanent-issues/{Id(demandId)}/documents/{kind}", ct);

    // ---- Daily duty issue and return (W2) ----
    public Task<IReadOnlyList<DutyIndentListItem>> DutyIndentsAsync(Guid unitId, CancellationToken ct) =>
        client.GetAsync<IReadOnlyList<DutyIndentListItem>>($"api/duty/indents?unitId={Id(unitId)}", ct);

    public Task<DutyIndentDetail> DutyIndentAsync(Guid indentId, CancellationToken ct) => client.GetAsync<DutyIndentDetail>($"api/duty/indents/{Id(indentId)}", ct);

    public Task<IReadOnlyList<SoldierListItem>> DutySoldiersAsync(Guid unitId, string? search, CancellationToken ct) =>
        client.GetAsync<IReadOnlyList<SoldierListItem>>($"api/duty/soldiers?unitId={Id(unitId)}&take=100" + (string.IsNullOrWhiteSpace(search) ? string.Empty : $"&search={Uri.EscapeDataString(search.Trim())}"), ct);

    public Task<DutyIndentSaved> CreateDutyIndentAsync(SaveDutyIndent command, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<DutyIndentSaved>("api/duty/indents", command, ct, idempotencyKey);

    public Task<DutyIndentSubmitted> SubmitDutyIndentAsync(Guid indentId, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<DutyIndentSubmitted>($"api/duty/indents/{Id(indentId)}/submit", null, ct, idempotencyKey);

    public Task CancelDutyIndentAsync(Guid indentId, string reason, CancellationToken ct) => client.PostAsync($"api/duty/indents/{Id(indentId)}/cancel", new ReasonRequest(reason), ct);

    public Task CancelDutyIndentLineAsync(Guid lineId, string reason, CancellationToken ct) => client.PostAsync($"api/duty/indent-lines/{Id(lineId)}/cancel", new ReasonRequest(reason), ct);

    public Task<DutyAvailable> DutyAvailableAsync(Guid indentId, Guid itemTypeId, CancellationToken ct) =>
        client.GetAsync<DutyAvailable>($"api/duty/indents/{Id(indentId)}/available?itemTypeId={Id(itemTypeId)}", ct);

    public Task<DutyIssuePrepared> PrepareDutyIssueAsync(PrepareDutyIssue command, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<DutyIssuePrepared>("api/duty/issues", command, ct, idempotencyKey);

    public Task<IReadOnlyList<DutyIssueLineView>> DutyIssueLinesAsync(Guid unitId, string statuses, CancellationToken ct) =>
        client.GetAsync<IReadOnlyList<DutyIssueLineView>>($"api/duty/issue-lines?unitId={Id(unitId)}&status={Uri.EscapeDataString(statuses)}", ct);

    public Task<CodeResponse> VerifyDutyIssueAsync(Guid lineId, VerifyDutyLineRequest request, CancellationToken ct) =>
        client.PostAsync<CodeResponse>($"api/duty/issue-lines/{Id(lineId)}/verify-issue", request, ct);

    public Task AcknowledgeDutyAsync(Guid lineId, string? remarks, CancellationToken ct) =>
        client.PostAsync($"api/duty/issue-lines/{Id(lineId)}/acknowledge", new AcknowledgeDutyRequest(remarks), ct);

    public Task<DutyReturnOutcome> PrepareDutyReturnAsync(PrepareDutyReturn command, CancellationToken ct) =>
        client.PostAsync<DutyReturnOutcome>("api/duty/returns", command, ct);

    public Task<CodeResponse> VerifyDutyReturnAsync(Guid lineId, VerifyDutyLineRequest request, CancellationToken ct) =>
        client.PostAsync<CodeResponse>($"api/duty/issue-lines/{Id(lineId)}/verify-return", request, ct);

    public Task ReportDutyDefectAsync(Guid lineId, string description, CancellationToken ct) =>
        client.PostAsync($"api/duty/issue-lines/{Id(lineId)}/defect", new DutyDefectRequest(description), ct);

    public Task<IReadOnlyList<DutyHandoverView>> DutyHandoversAsync(Guid unitId, CancellationToken ct) =>
        client.GetAsync<IReadOnlyList<DutyHandoverView>>($"api/duty/handovers?unitId={Id(unitId)}", ct);

    public Task<DutyIdResponse> RecordDutyHandoverAsync(RecordDutyHandover command, CancellationToken ct) => client.PostAsync<DutyIdResponse>("api/duty/handovers", command, ct);

    public Task VerifyDutyHandoverAsync(Guid handoverId, CancellationToken ct) => client.PostAsync($"api/duty/handovers/{Id(handoverId)}/verify", null, ct);

    public Task<DutyDayCloseSheet> DutyDayCloseSheetAsync(Guid unitId, DateOnly date, CancellationToken ct) =>
        client.GetAsync<DutyDayCloseSheet>($"api/duty/day-close/sheet?unitId={Id(unitId)}&date={date:yyyy-MM-dd}", ct);

    public Task<DutyIdResponse> CloseDutyDayAsync(CloseDutyDay command, CancellationToken ct) => client.PostAsync<DutyIdResponse>("api/duty/day-close", command, ct);

    public Task<IReadOnlyList<DutyDayCloseView>> DutyDayClosesAsync(Guid unitId, CancellationToken ct) =>
        client.GetAsync<IReadOnlyList<DutyDayCloseView>>($"api/duty/day-closes?unitId={Id(unitId)}", ct);

    public Task<DutyEscalationResult> RunDutyOverdueCheckAsync(Guid unitId, CancellationToken ct) =>
        client.PostAsync<DutyEscalationResult>($"api/duty/overdue-check?unitId={Id(unitId)}", null, ct);

    public Task<DownloadedFile> DutyDocumentAsync(string kind, Guid? unitId, Guid? id, DateOnly? date, CancellationToken ct) =>
        client.DownloadAsync($"api/duty/documents/{kind}?" + string.Join('&', new[]
        {
            unitId is { } u ? $"unitId={Id(u)}" : null,
            id is { } i ? $"id={Id(i)}" : null,
            date is { } d ? $"date={d:yyyy-MM-dd}" : null,
        }.Where(x => x is not null)), ct);

    public Task<IReadOnlyList<DelegationListItem>> DelegationsAsync(Guid unitId, CancellationToken ct) => client.GetAsync<IReadOnlyList<DelegationListItem>>($"api/delegations?unitId={Id(unitId)}", ct);

    public Task<IReadOnlyList<ApproverCandidate>> RosterCandidatesAsync(Guid unitId, CancellationToken ct) => client.GetAsync<IReadOnlyList<ApproverCandidate>>($"api/delegations/candidates?unitId={Id(unitId)}", ct);

    public Task<Guid> CreateDelegationAsync(CreateDelegation command, CancellationToken ct) => client.PostAsync<Guid>("api/delegations", command, ct);

    public Task CancelDelegationAsync(Guid id, CancellationToken ct) => client.PostAsync($"api/delegations/{Id(id)}/cancel", null, ct);

    public Task<Guid> PrepareVoucherAsync(Guid demandId, CancellationToken ct) => client.PostAsync<Guid>($"api/permanent-issues/{Id(demandId)}/voucher", null, ct);

    public Task ConfirmServiceabilityAsync(Guid handoverId, ServiceabilityRequest request, CancellationToken ct) => client.PostAsync($"api/issue-handovers/{Id(handoverId)}/serviceability", request, ct);

    public Task HandoverStepAsync(Guid handoverId, string step, string? remarks, CancellationToken ct) => client.PostAsync($"api/issue-handovers/{Id(handoverId)}/{step}", new HandoverStepRequest(remarks), ct);

    // ---- Demands, dispatch and workflow guidance ----
    public Task<Page<DemandListItem>> DemandsAsync(Guid unitId, string? status, CancellationToken ct) =>
        client.GetAsync<Page<DemandListItem>>($"api/demands?unitId={Id(unitId)}&take=200" + (status is null ? string.Empty : $"&status={Uri.EscapeDataString(status)}"), ct);

    public Task<DemandDetail> DemandAsync(Guid id, CancellationToken ct) => client.GetAsync<DemandDetail>($"api/demands/{Id(id)}", ct);

    public Task<DemandCreated> CreateDemandAsync(CreateDemand command, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<DemandCreated>("api/demands", command, ct, idempotencyKey);

    public Task UpdateDemandAsync(Guid id, UpdateDemand command, CancellationToken ct) => client.PutAsync($"api/demands/{Id(id)}", command, ct);

    public Task<DemandSubmitted> SubmitDemandAsync(Guid id, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<DemandSubmitted>($"api/demands/{Id(id)}/submit", null, ct, idempotencyKey);

    public Task CancelDemandAsync(Guid id, string reason, CancellationToken ct) => client.PostAsync($"api/demands/{Id(id)}/cancel", new ReasonRequest(reason), ct);

    public Task LinkDispatchAsync(Guid demandId, Guid dispatchDocumentId, CancellationToken ct) =>
        client.PostAsync($"api/demands/{Id(demandId)}/dispatches", new DispatchLinkRequest(dispatchDocumentId), ct);

    public Task<DocumentCreated> CreateDispatchReceiptAsync(CreateDispatchReceipt command, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<DocumentCreated>("api/documents/dispatch-receipts", command, ct, idempotencyKey);

    public Task AcknowledgeReceiptAsync(Guid documentId, CancellationToken ct) => client.PostAsync($"api/documents/{Id(documentId)}/acknowledge", null, ct);

    /// <summary>The soldier acknowledges an issue or return (Kote SOP #58, #64).</summary>
    public Task AcknowledgePersonAsync(Guid documentId, Guid? personId, CancellationToken ct, string? idempotencyKey = null) => client.PostAsync($"api/documents/{Id(documentId)}/acknowledge", new { personId }, ct, idempotencyKey);

    public Task<WorkflowGuidance> GuidanceAsync(string subjectType, Guid subjectId, CancellationToken ct) =>
        client.GetAsync<WorkflowGuidance>($"api/workflow/guidance?subjectType={Uri.EscapeDataString(subjectType)}&subjectId={Id(subjectId)}", ct);

    /// <summary>Whether the signed-in user can decide the current step now, under the active profile.</summary>
    public Task<StepEligibility> EligibilityAsync(Guid requestId, CancellationToken ct) => client.GetAsync<StepEligibility>($"api/approvals/{Id(requestId)}/eligibility", ct);

    public Task<PersonProfileView> SoldierAsync(Guid id, CancellationToken ct) => client.GetAsync<PersonProfileView>($"api/soldiers/{Id(id)}", ct);

    public Task<SoldierCreated> CreateSoldierAsync(CreateSoldier command, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<SoldierCreated>("api/soldiers", command, ct, idempotencyKey);

    public Task UpdateSoldierAsync(Guid id, UpdateSoldier command, CancellationToken ct) => client.PutAsync($"api/soldiers/{Id(id)}", command, ct);

    public Task TransferSoldierAsync(Guid id, Guid unitId, CancellationToken ct) => client.PostAsync($"api/soldiers/{Id(id)}/transfer", new { unitId }, ct);

    public Task ResubmitSoldierAsync(Guid id, CancellationToken ct) => client.PostAsync($"api/soldiers/{Id(id)}/resubmit", null, ct);

    public Task SetPersonStatusAsync(Guid id, string statusCode, CancellationToken ct) => client.PutAsync($"api/personnel/{Id(id)}/status", new { statusCode }, ct);

    public Task ForwardDemandExternalAsync(Guid demandId, CancellationToken ct) => client.PostAsync($"api/demands/{Id(demandId)}/forward-external", null, ct);

    public Task<DownloadedFile> ItemImageAsync(Guid itemTypeId, CancellationToken ct) => client.DownloadAsync($"api/catalogue/item-types/{Id(itemTypeId)}/image", ct);

    public Task SetItemImageAsync(Guid itemTypeId, byte[] content, string sourceNote, CancellationToken ct) =>
        client.PutAsync($"api/catalogue/item-types/{Id(itemTypeId)}/image", new { content, sourceNote }, ct);

    public Task<IReadOnlyList<WorkTask>> TasksAsync(CancellationToken ct) => client.GetAsync<IReadOnlyList<WorkTask>>("api/workflow/tasks", ct);

    /// <summary>Decision with an explicit code: APPROVED, REJECTED or RETURNED (return for correction).</summary>
    public Task<CodeResponse> DecideAsync(Guid requestId, string decision, string? remarks, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<CodeResponse>($"api/approvals/{Id(requestId)}/decision", new DecisionRequest(decision == "APPROVED", remarks, decision), ct, idempotencyKey);

    public Task<IReadOnlyList<TeamListItem>> TeamsAsync(Guid unitId, CancellationToken ct) => client.GetAsync<IReadOnlyList<TeamListItem>>($"api/personnel/teams?unitId={Id(unitId)}", ct);

    public Task<IReadOnlyList<AssignmentLineView>> AssignmentLinesAsync(Guid assignmentId, CancellationToken ct) =>
        client.GetAsync<IReadOnlyList<AssignmentLineView>>($"api/assignments/{Id(assignmentId)}/lines", ct);

    public Task<ApprovalRequestDetail> ApprovalRequestAsync(Guid id, CancellationToken ct) => client.GetAsync<ApprovalRequestDetail>($"api/approvals/{Id(id)}", ct);

    public Task<IReadOnlyList<ApprovalRuleListItem>> ApprovalRulesAsync(CancellationToken ct) => client.GetAsync<IReadOnlyList<ApprovalRuleListItem>>("api/approvals/rules", ct);

    public Task<IdResponse> CreateApprovalRuleAsync(CreateApprovalRule command, CancellationToken ct) => client.PostAsync<IdResponse>("api/approvals/rules", command, ct);

    // ---- Draft editing, reversals and periods ----
    public Task ReplaceDocumentLinesAsync(Guid id, IReadOnlyList<DocumentLineInput> lines, CancellationToken ct) => client.PutAsync($"api/documents/{Id(id)}/lines", lines, ct);

    public Task<DocumentCreated> CreateReversalAsync(CreateReversal command, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<DocumentCreated>("api/documents/reversals", command, ct, idempotencyKey);

    public Task<IdResponse> CreateNextPeriodAsync(Guid unitId, CancellationToken ct) => client.PostAsync<IdResponse>("api/periods/next", new { unitId }, ct);

    public Task ClosePeriodAsync(Guid periodId, CancellationToken ct) => client.PostAsync($"api/periods/{Id(periodId)}/close", null, ct);

    public Task<IdResponse> RequestPeriodReopenAsync(Guid periodId, CancellationToken ct) => client.PostAsync<IdResponse>($"api/periods/{Id(periodId)}/reopen-request", null, ct);

    // ---- Inspections ----
    public Task<IReadOnlyList<InspectionTypeListItem>> InspectionTypesAsync(CancellationToken ct) => client.GetAsync<IReadOnlyList<InspectionTypeListItem>>("api/maintenance/inspection-types", ct);

    public Task<IReadOnlyList<TemplateView>> TemplatesAsync(CancellationToken ct) => client.GetAsync<IReadOnlyList<TemplateView>>("api/maintenance/templates", ct);

    public Task<IReadOnlyList<ScheduleListItem>> SchedulesAsync(Guid unitId, CancellationToken ct) => client.GetAsync<IReadOnlyList<ScheduleListItem>>($"api/maintenance/schedules?unitId={Id(unitId)}", ct);

    public Task<InspectionDetail> InspectionAsync(Guid id, CancellationToken ct) => client.GetAsync<InspectionDetail>($"api/maintenance/inspections/{Id(id)}", ct);

    public Task<IdResponse> CreateInspectionAsync(CreateInspection command, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<IdResponse>("api/maintenance/inspections", command, ct, idempotencyKey);

    public Task<IdResponse> RecordInspectionItemAsync(Guid inspectionId, InspectionItemRequest request, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<IdResponse>($"api/maintenance/inspections/{Id(inspectionId)}/items", request, ct, idempotencyKey);

    public Task<CodeResponse> SubmitInspectionAsync(Guid inspectionId, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<CodeResponse>($"api/maintenance/inspections/{Id(inspectionId)}/submit", null, ct, idempotencyKey);

    // ---- Stock checks ----
    public Task<VerificationDetail> VerificationAsync(Guid id, CancellationToken ct) => client.GetAsync<VerificationDetail>($"api/reconciliation/verifications/{Id(id)}", ct);

    public Task<IdResponse> StartVerificationAsync(VerificationRequest request, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<IdResponse>("api/reconciliation/verifications", request, ct, idempotencyKey);

    public Task<IdResponse> RecordCountAsync(Guid verificationId, CountRequest request, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<IdResponse>($"api/reconciliation/verifications/{Id(verificationId)}/counts", request, ct, idempotencyKey);

    public Task<IReadOnlyList<Guid>> CompleteVerificationAsync(Guid verificationId, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<IReadOnlyList<Guid>>($"api/reconciliation/verifications/{Id(verificationId)}/complete", null, ct, idempotencyKey);

    // ---- Catalogue maintenance ----
    public Task<IdResponse> CreateCategoryAsync(CreateItemCategory command, CancellationToken ct) => client.PostAsync<IdResponse>("api/catalogue/categories", command, ct);

    public Task<IdResponse> CreateItemTypeAsync(CreateItemType command, CancellationToken ct) => client.PostAsync<IdResponse>("api/catalogue/item-types", command, ct);

    // ---- Administration ----
    public Task<IReadOnlyList<SettingView>> SettingsAsync(CancellationToken ct) => client.GetAsync<IReadOnlyList<SettingView>>("api/admin/settings", ct);

    public Task SetSettingAsync(string key, string value, CancellationToken ct) => client.PutAsync($"api/admin/settings/{Uri.EscapeDataString(key)}", new { value }, ct);

    public Task<IReadOnlyList<LookupListView>> LookupsAsync(CancellationToken ct) => client.GetAsync<IReadOnlyList<LookupListView>>("api/lookups", ct);

    public Task<IdResponse> CreateLookupValueAsync(CreateLookupValue command, CancellationToken ct) => client.PostAsync<IdResponse>("api/admin/lookup-values", command, ct);

    public Task SetLookupValueActiveAsync(Guid id, bool isActive, CancellationToken ct) => client.PutAsync($"api/admin/lookup-values/{Id(id)}/active", new { isActive }, ct);

    public Task<IReadOnlyDictionary<string, string>> TermsAsync(string language, CancellationToken ct) =>
        client.GetAsync<IReadOnlyDictionary<string, string>>($"api/terms/{Uri.EscapeDataString(language)}", ct);

    public Task<Page<AuditListItem>> AuditAsync(ListQuery q, CancellationToken ct) => client.GetAsync<Page<AuditListItem>>(ApiClient.WithQuery("api/admin/audit", q), ct);

    public Task<Page<SecurityEventListItem>> SecurityEventsAsync(ListQuery q, CancellationToken ct) =>
        client.GetAsync<Page<SecurityEventListItem>>(ApiClient.WithQuery("api/admin/security-events", q), ct);

    /// <summary>Holdings-versus-ledger differences (shape kept opaque: the UI shows the count and raw facets).</summary>
    public Task<IReadOnlyList<JsonElement>> LedgerIntegrityAsync(CancellationToken ct) => client.GetAsync<IReadOnlyList<JsonElement>>("api/admin/ledger-integrity", ct);

    public Task<IReadOnlyList<BackupManifest>> BackupsAsync(CancellationToken ct) => client.GetAsync<IReadOnlyList<BackupManifest>>("api/admin/backups", ct);

    public Task<BackupManifest> CreateBackupAsync(CancellationToken ct, string? idempotencyKey = null) => client.PostAsync<BackupManifest>("api/admin/backups", null, ct, idempotencyKey);

    public Task<BackupVerification> VerifyBackupAsync(string fileName, CancellationToken ct) =>
        client.PostAsync<BackupVerification>($"api/admin/backups/{Uri.EscapeDataString(fileName)}/verify", null, ct);

    public Task<BackupManifest> RestoreBackupAsync(string fileName, string confirmFileName, CancellationToken ct, string? idempotencyKey = null) =>
        client.PostAsync<BackupManifest>("api/admin/backups/restore", new RestoreRequest(fileName, confirmFileName), ct, idempotencyKey);

    // ---- Inspection & verification ----
    public Task<IReadOnlyList<VerTypeItem>> VerTypesAsync(CancellationToken ct) => client.GetAsync<IReadOnlyList<VerTypeItem>>("api/verification/types", ct);

    public Task<VerOverview> VerOverviewAsync(Guid unitId, CancellationToken ct) => client.GetAsync<VerOverview>($"api/verification/overview?unitId={Id(unitId)}", ct);

    public Task<IReadOnlyList<AppointmentListItem>> VerAppointmentsAsync(Guid unitId, CancellationToken ct) => client.GetAsync<IReadOnlyList<AppointmentListItem>>($"api/verification/appointments?unitId={Id(unitId)}", ct);

    public Task<IReadOnlyList<VerPerson>> VerPeopleAsync(Guid unitId, CancellationToken ct) => client.GetAsync<IReadOnlyList<VerPerson>>($"api/verification/people?unitId={Id(unitId)}", ct);

    public Task<IReadOnlyList<VerScheduleItem>> VerSchedulesAsync(Guid unitId, CancellationToken ct) => client.GetAsync<IReadOnlyList<VerScheduleItem>>($"api/verification/schedules?unitId={Id(unitId)}", ct);

    public Task<IdResponse> CreateVerScheduleAsync(CreateVerSchedule command, CancellationToken ct) => client.PostAsync<IdResponse>("api/verification/schedules", command, ct);

    public Task SuspendVerScheduleAsync(Guid id, bool suspended, string reason, CancellationToken ct) =>
        client.PostAsync($"api/verification/schedules/{Id(id)}/suspend", new { suspended, reason }, ct);

    public Task<VerGenerationResult> VerGenerateAsync(Guid unitId, CancellationToken ct) => client.PostAsync<VerGenerationResult>("api/verification/generate", new { unitId }, ct);

    public Task<IReadOnlyList<VerExceptionItem>> VerExceptionsAsync(Guid unitId, bool openOnly, CancellationToken ct) =>
        client.GetAsync<IReadOnlyList<VerExceptionItem>>($"api/verification/exceptions?unitId={Id(unitId)}&openOnly={(openOnly ? "true" : "false")}", ct);

    public Task ResolveVerExceptionAsync(Guid id, CancellationToken ct) => client.PostAsync($"api/verification/exceptions/{Id(id)}/resolve", null, ct);

    public Task<IdResponse> RequestVerSpecialAsync(RequestVerSpecial command, CancellationToken ct) => client.PostAsync<IdResponse>("api/verification/special", command, ct);

    public Task<IReadOnlyList<VerOccurrenceItem>> VerOccurrencesAsync(Guid unitId, string view, string? search, CancellationToken ct) =>
        client.GetAsync<IReadOnlyList<VerOccurrenceItem>>($"api/verification/occurrences?unitId={Id(unitId)}&view={Uri.EscapeDataString(view)}"
            + (string.IsNullOrWhiteSpace(search) ? string.Empty : $"&search={Uri.EscapeDataString(search)}"), ct);

    /// <summary>The inspection history: every inspection of the unit, narrowed by status, type, frequency, due-date range and free text.</summary>
    public Task<IReadOnlyList<VerOccurrenceItem>> VerOccurrenceHistoryAsync(
        Guid unitId, string? search, string? statusCode, Guid? typeId, string? frequencyCode, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        var url = $"api/verification/occurrences?unitId={Id(unitId)}&view=all";
        if (!string.IsNullOrWhiteSpace(search)) { url += $"&search={Uri.EscapeDataString(search.Trim())}"; }
        if (!string.IsNullOrWhiteSpace(statusCode)) { url += $"&status={Uri.EscapeDataString(statusCode)}"; }
        if (typeId is { } t) { url += $"&typeId={Id(t)}"; }
        if (!string.IsNullOrWhiteSpace(frequencyCode)) { url += $"&frequency={Uri.EscapeDataString(frequencyCode)}"; }
        if (from is { } f) { url += $"&from={f:yyyy-MM-dd}"; }
        if (to is { } e) { url += $"&to={e:yyyy-MM-dd}"; }
        return client.GetAsync<IReadOnlyList<VerOccurrenceItem>>(url, ct);
    }

    public Task<VerOccurrenceDetail> VerOccurrenceAsync(Guid id, CancellationToken ct) => client.GetAsync<VerOccurrenceDetail>($"api/verification/occurrences/{Id(id)}", ct);

    public Task<VerContext> VerContextAsync(Guid id, CancellationToken ct) => client.GetAsync<VerContext>($"api/verification/occurrences/{Id(id)}/context", ct);

    public Task<IReadOnlyList<VerCandidate>> VerCandidatesAsync(Guid id, CancellationToken ct) => client.GetAsync<IReadOnlyList<VerCandidate>>($"api/verification/occurrences/{Id(id)}/candidates", ct);

    public Task<IReadOnlyList<VerCandidate>> VerInspectorCandidatesAsync(Guid unitId, Guid inspectionTypeId, CancellationToken ct) =>
        client.GetAsync<IReadOnlyList<VerCandidate>>($"api/verification/inspector-candidates?unitId={Id(unitId)}&typeId={Id(inspectionTypeId)}", ct);

    public Task VerAssignAsync(Guid id, Guid inspectorUserId, string? reason, CancellationToken ct) =>
        client.PostAsync($"api/verification/occurrences/{Id(id)}/assign", new { inspectorUserId, reason }, ct);

    public Task VerCancelAsync(Guid id, string reason, CancellationToken ct) => client.PostAsync($"api/verification/occurrences/{Id(id)}/cancel", new { reason }, ct);

    public Task VerStartAsync(Guid id, CancellationToken ct) => client.PostAsync($"api/verification/occurrences/{Id(id)}/start", null, ct);

    public Task VerSaveResponsesAsync(Guid id, IReadOnlyList<VerResponseInput> responses, string? summaryRemarks, CancellationToken ct) =>
        client.PostAsync($"api/verification/occurrences/{Id(id)}/responses", new { responses, summaryRemarks }, ct);

    public Task VerSubmitAsync(Guid id, CancellationToken ct) => client.PostAsync($"api/verification/occurrences/{Id(id)}/submit", null, ct);

    public Task VerStartReviewAsync(Guid id, CancellationToken ct) => client.PostAsync($"api/verification/occurrences/{Id(id)}/review/start", null, ct);

    public Task VerReturnReportAsync(Guid id, string reason, CancellationToken ct) => client.PostAsync($"api/verification/occurrences/{Id(id)}/review/return", new { reason }, ct);

    public Task VerAcceptReportAsync(Guid id, string? remarks, CancellationToken ct) => client.PostAsync($"api/verification/occurrences/{Id(id)}/review/accept", new { remarks }, ct);

    public Task VerCloseAsync(Guid id, CancellationToken ct) => client.PostAsync($"api/verification/occurrences/{Id(id)}/close", null, ct);

    public Task<IReadOnlyList<VerObservationItem>> VerObservationsAsync(Guid? unitId, string view, string? search, CancellationToken ct) =>
        client.GetAsync<IReadOnlyList<VerObservationItem>>($"api/verification/observations?view={Uri.EscapeDataString(view)}"
            + (unitId is { } u ? $"&unitId={Id(u)}" : string.Empty) + (string.IsNullOrWhiteSpace(search) ? string.Empty : $"&search={Uri.EscapeDataString(search)}"), ct);

    public Task<IdResponse> VerSaveObservationAsync(SaveVerObservation command, CancellationToken ct) => client.PostAsync<IdResponse>("api/verification/observations", command, ct);

    public Task VerWithdrawObservationAsync(Guid id, string reason, CancellationToken ct) => client.PostAsync($"api/verification/observations/{Id(id)}/withdraw", new { reason }, ct);

    public Task VerAssignOwnerAsync(Guid id, Guid ownerUserId, DateOnly targetDate, CancellationToken ct) =>
        client.PostAsync($"api/verification/observations/{Id(id)}/owner", new { ownerUserId, targetDate }, ct);

    public Task VerStartActionAsync(Guid id, CancellationToken ct) => client.PostAsync($"api/verification/observations/{Id(id)}/start", null, ct);

    public Task VerSubmitClosureAsync(Guid id, string remarks, string evidenceReference, CancellationToken ct) =>
        client.PostAsync($"api/verification/observations/{Id(id)}/closure", new { remarks, evidenceReference }, ct);

    public Task VerStartVerificationAsync(Guid id, CancellationToken ct) => client.PostAsync($"api/verification/observations/{Id(id)}/verification/start", null, ct);

    public Task VerVerifyClosureAsync(Guid id, string? remarks, CancellationToken ct) => client.PostAsync($"api/verification/observations/{Id(id)}/verify", new { remarks }, ct);

    public Task VerReturnActionAsync(Guid id, string reason, CancellationToken ct) => client.PostAsync($"api/verification/observations/{Id(id)}/return", new { reason }, ct);

    public Task VerReopenAsync(Guid id, string reason, CancellationToken ct) => client.PostAsync($"api/verification/observations/{Id(id)}/reopen", new { reason }, ct);

    public Task<IReadOnlyList<VerAuthorityItem>> VerAuthoritiesAsync(CancellationToken ct) => client.GetAsync<IReadOnlyList<VerAuthorityItem>>("api/verification/authorities", ct);

    public Task<IdResponse> RecordVerAuthorityAsync(RecordVerAuthority command, CancellationToken ct) => client.PostAsync<IdResponse>("api/verification/authorities", command, ct);

    public Task WithdrawVerAuthorityAsync(Guid id, string reason, CancellationToken ct) => client.PostAsync($"api/verification/authorities/{Id(id)}/withdraw", new { reason }, ct);

    public Task VerProgressAsync(Guid id, string note, CancellationToken ct) => client.PostAsync($"api/verification/observations/{Id(id)}/progress", new { note }, ct);

    public Task<IReadOnlyList<VerEventItem>> VerObservationHistoryAsync(Guid id, CancellationToken ct) =>
        client.GetAsync<IReadOnlyList<VerEventItem>>($"api/verification/observations/{Id(id)}/history", ct);

    public Task<IReadOnlyList<VerReportRow>> VerReportAsync(Guid unitId, string? frequency, string? status, bool openObservationsOnly, CancellationToken ct) =>
        client.GetAsync<IReadOnlyList<VerReportRow>>($"api/verification/report?unitId={Id(unitId)}" + (string.IsNullOrWhiteSpace(frequency) ? string.Empty : $"&frequency={Uri.EscapeDataString(frequency)}")
            + (string.IsNullOrWhiteSpace(status) ? string.Empty : $"&status={Uri.EscapeDataString(status)}") + (openObservationsOnly ? "&openObservationsOnly=true" : string.Empty), ct);
}
