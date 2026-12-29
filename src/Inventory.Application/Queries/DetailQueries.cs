using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Identity;
using Inventory.Application.Modules.Maintenance;
using Inventory.Application.Modules.Reconciliation;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Reconciliation;
using Inventory.Domain.Modules.Transactions;

namespace Inventory.Application.Queries;

// ---- Read models for detail screens (all read-only; no business rule is decided here) ----

/// <summary>A role grant of the signed-in user with the permission codes the role holds; <see cref="PortalCode"/> names the role's workspace.</summary>
public sealed record ProfileGrant(
    string RoleCode, string RoleName, Guid ScopeUnitId, bool IncludeSubunits, DateOnly ValidFrom, DateOnly? ValidTo, IReadOnlyList<string> Permissions,
    Guid UserRoleId, string? PortalCode = null);

/// <summary>The signed-in user: identity and the grants in force today (scope = unit, with or without its sub-units).</summary>
public sealed record SessionProfile(
    Guid UserId, string Username, string DisplayName, Guid? PersonId, bool MustChangePassword, IReadOnlyList<ProfileGrant> Grants);

public sealed record TeamListItem(Guid Id, Guid UnitId, string TeamCode, string Name, Guid? LeaderPersonId, bool IsActive);

/// <summary>An issued line of an assignment with what has already come back on posted returns.</summary>
public sealed record AssignmentLineView(Guid LineId, int LineNo, Guid ItemTypeId, Guid? SerializedItemId, Guid? LotId, int Issued, int Returned)
{
    public int Outstanding => Math.Max(0, Issued - Returned);
}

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

public sealed record InspectionDetail(
    InspectionListItem Inspection, Guid? TemplateId, Guid? ScheduleId, Guid? InspectorPersonId, string? SourceReference, string? Remarks, Guid? ApprovalRequestId,
    IReadOnlyList<InspectionItemView> Items, InspectionOverview? Overview = null);

/// <summary>A count against the book (ledger) quantity captured when the count was recorded (masked during an open blind count).</summary>
public sealed record CountLineView(Guid Id, Guid ItemTypeId, Guid? SerializedItemId, Guid? LotId, int BookQuantity, int CountedQuantity, string? Remarks, bool BookHidden = false)
{
    public int Difference => BookHidden ? 0 : CountedQuantity - BookQuantity;
}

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

/// <summary>Read model for Annex C inspection observations and Annex E monthly review actions.</summary>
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
    Guid RecordedByUserId);

/// <summary>Raw read bundle for rendering an HTML stock-verification count sheet.</summary>
public sealed record VerificationCountSheetData(
    VerificationDetail Detail,
    string UnitName,
    string? StoreName,
    IReadOnlyList<CountSheetLine> Lines,
    IReadOnlyList<string> MemberNames);

/// <summary>Raw read bundle for rendering an HTML inspection checklist.</summary>
public sealed record InspectionChecklistData(
    InspectionDetail Detail,
    string UnitName,
    string InspectionTypeName,
    string? StoreName,
    TemplateView? Template,
    IReadOnlyDictionary<Guid, string> SerialNumbers);

/// <summary>Raw read bundle for the printable record of a training firing: the order and rounds, and the inspection behind each step (null while the step is pending).</summary>
public sealed record FiringRecordData(
    FiringListItem Firing,
    string UnitName,
    IReadOnlyList<(string Title, InspectionChecklistData? Sheet)> Steps);

public sealed record ApprovalRuleStepView(int StepNo, Guid? RequiredRoleId, string? RequiredRoleCode, Guid? RequiredAppointmentId, bool AllowPriorStepApprover, string StepActionCode = "APPROVE");

public sealed record ApprovalRuleListItem(
    Guid Id, string ActionCode, Guid? ScopeUnitId, bool IncludeSubunits, bool RequiresApproval, DateOnly EffectiveFrom, DateOnly? EffectiveTo, string? Remarks,
    IReadOnlyList<ApprovalRuleStepView> Steps);

public sealed record ApprovalStepView(
    int StepNo, string? RequiredRoleCode, string? DecisionCode, string? DecidedByName, DateTime? DecidedAt, string? Remarks,
    string StepActionCode = "APPROVE", string? RequiredRoleName = null, string? PortalCode = null);

public sealed record ApprovalRequestDetail(ApprovalRequestListItem Request, IReadOnlyList<ApprovalStepView> Steps);

public sealed record PostingView(Guid UnitId, string UnitName, string PostingTypeCode, DateOnly FromDate, DateOnly? ToDate);

/// <summary>Items the soldier holds now (from the holdings projection).</summary>
public sealed record HeldItemView(Guid ItemTypeId, string ItemCode, string ItemName, string? SerialNumber, string? LotNumber, string PresenceCode, int Quantity);

/// <summary>An issue or return in the soldier's custody history.</summary>
public sealed record CustodyEventView(Guid DocumentId, string DocumentNumber, string DocumentKindCode, DateTime EffectiveAt, string ItemName, string? SerialNumber, int Quantity);

public sealed record PersonProfileView(
    Guid Id, string PersonnelNumber, string FullName, string? FullNameLocal, Guid? RankValueId, string StatusCode, string? Remarks, Guid? UnitId,
    string? RegistrationStatus, Guid? RegistrationRequestId, IReadOnlyList<PostingView> Postings, IReadOnlyList<HeldItemView> Holdings, IReadOnlyList<CustodyEventView> History);

/// <summary>Read port for the detail queries (AsNoTracking, projected). Unit filters include sub-units.</summary>
public interface IDetailQueryData
{
    Task<IReadOnlyList<ProfileGrant>> ActiveGrantsAsync(Guid userId, DateOnly today, CancellationToken cancellationToken);

    Task<IReadOnlyList<TeamListItem>> TeamsAsync(Guid unitId, CancellationToken cancellationToken);

    Task<PersonProfileView?> PersonProfileAsync(Guid personId, CancellationToken cancellationToken);

    Task<IReadOnlyList<InspectionTypeListItem>> InspectionTypesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<TemplateView>> TemplatesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<ScheduleListItem>> SchedulesAsync(Guid unitId, CancellationToken cancellationToken);

    Task<InspectionDetail?> InspectionAsync(Guid inspectionId, CancellationToken cancellationToken);

    Task<VerificationDetail?> VerificationAsync(Guid verificationId, CancellationToken cancellationToken);

    Task<VerificationCountSheetData?> VerificationCountSheetAsync(Guid verificationId, bool blind, CancellationToken cancellationToken);

    Task<InspectionChecklistData?> InspectionChecklistAsync(Guid inspectionId, CancellationToken cancellationToken);

    Task<FiringRecordData?> FiringRecordAsync(Guid firingId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ReviewActionListItem>> ReviewActionsAsync(Guid unitId, string? kindCode, string? reviewMonth, CancellationToken cancellationToken);

    Task<IReadOnlyList<ApprovalRuleListItem>> ApprovalRulesAsync(CancellationToken cancellationToken);

    Task<ApprovalRequestDetail?> ApprovalRequestAsync(Guid requestId, CancellationToken cancellationToken);

    Task<Guid?> AssignmentUnitAsync(Guid assignmentId, CancellationToken cancellationToken);

    Task<Guid?> AssignmentIssueDocumentAsync(Guid assignmentId, CancellationToken cancellationToken);
}

/// <summary>
/// Authorized detail queries used by the desktop client. Read rules follow the list rules of
/// <see cref="ListQueries"/>: unit-scoped data needs the governing permission on the unit
/// (sub-units included); reference data (inspection types and templates) is readable by any active user.
/// </summary>
public sealed class DetailQueries(
    IDetailQueryData data,
    IListQueryData lists,
    ITransactionData transactions,
    IIdentityData identity,
    IAdministrationReader administration,
    IObservationEvidenceStore evidenceStore,
    ICurrentUser currentUser,
    IAccessControl access,
    IClock clock)
{
    /// <summary>
    /// The signed-in user's own identity and grants. Allowed while a password change is pending (the
    /// client needs it to show the change-password step); refused for disabled, locked-out and System accounts.
    /// </summary>
    public async Task<SessionProfile> ProfileAsync(CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            throw new AccessDeniedException("session");
        }

        var user = await identity.FindUserAsync(userId, cancellationToken).ConfigureAwait(false);
        if (user is null || user.IsSystem || user.StatusCode != UserStatuses.Active || (user.LockoutUntilAt is { } until && until > clock.UtcNow))
        {
            throw new AccessDeniedException("session");
        }

        var today = await administration.GetLocalTodayAsync(clock, cancellationToken).ConfigureAwait(false);
        var grants = user.MustChangePassword ? [] : await data.ActiveGrantsAsync(userId, today, cancellationToken).ConfigureAwait(false);
        return new SessionProfile(user.Id, user.Username, user.DisplayName, user.PersonId, user.MustChangePassword, grants);
    }

    /// <summary>
    /// A soldier''s record with current holdings and custody history, for people who manage or view personnel or
    /// verify records of the soldier''s unit. A record without a unit needs personnel rights installation-wide.
    /// </summary>
    public async Task<PersonProfileView> PersonProfileAsync(Guid personId, CancellationToken cancellationToken)
    {
        var profile = Guard.Found(await data.PersonProfileAsync(personId, cancellationToken).ConfigureAwait(false), "Person", personId);
        // A soldier may always read their own record and what is on their charge (Kote SOP soldier self-service, P10).
        if (currentUser.UserId is { } self && (await identity.FindUserAsync(self, cancellationToken).ConfigureAwait(false))?.PersonId == personId)
        {
            return profile;
        }

        if (profile.UnitId is { } unitId)
        {
            await DemandAnyAsync(unitId, cancellationToken, PermissionCatalog.PersonnelManage, PermissionCatalog.AssignmentManage, PermissionCatalog.ApprovalDecide).ConfigureAwait(false);
        }
        else
        {
            await access.DemandInstallationWideAsync(PermissionCatalog.PersonnelManage, cancellationToken).ConfigureAwait(false);
        }

        return profile;
    }

    public async Task<IReadOnlyList<TeamListItem>> TeamsAsync(Guid unitId, CancellationToken cancellationToken)
    {
        await DemandAnyAsync(unitId, cancellationToken, PermissionCatalog.PersonnelManage, PermissionCatalog.AssignmentManage).ConfigureAwait(false);
        return await data.TeamsAsync(unitId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The issued lines of an assignment with the quantity already returned on posted, not reversed returns.</summary>
    public async Task<IReadOnlyList<AssignmentLineView>> AssignmentLinesAsync(Guid assignmentId, CancellationToken cancellationToken)
    {
        var unitId = await data.AssignmentUnitAsync(assignmentId, cancellationToken).ConfigureAwait(false)
            ?? throw new NotFoundException("Assignment", assignmentId);
        await DemandAnyAsync(unitId, cancellationToken, PermissionCatalog.StockView, PermissionCatalog.AssignmentManage).ConfigureAwait(false);
        var issueId = (await data.AssignmentIssueDocumentAsync(assignmentId, cancellationToken).ConfigureAwait(false))!.Value;
        var detail = Guard.Found(await lists.DocumentAsync(issueId, cancellationToken).ConfigureAwait(false), "Document", issueId);
        var result = new List<AssignmentLineView>();
        foreach (var line in detail.Lines)
        {
            var returned = await transactions.GetAccountedQuantityAsync(line.Id, DocumentKinds.Return, cancellationToken).ConfigureAwait(false);
            result.Add(new AssignmentLineView(line.Id, line.LineNo, line.ItemTypeId, line.SerializedItemId, line.LotId, line.Quantity, returned));
        }

        return result;
    }

    public async Task<IReadOnlyList<InspectionTypeListItem>> InspectionTypesAsync(CancellationToken cancellationToken)
    {
        await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        return await data.InspectionTypesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<TemplateView>> TemplatesAsync(CancellationToken cancellationToken)
    {
        await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        return await data.TemplatesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ScheduleListItem>> SchedulesAsync(Guid unitId, CancellationToken cancellationToken)
    {
        await DemandAnyAsync(unitId, cancellationToken, PermissionCatalog.MaintenanceRecord, PermissionCatalog.MaintenanceManage, PermissionCatalog.StockView).ConfigureAwait(false);
        return await data.SchedulesAsync(unitId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<InspectionDetail> InspectionAsync(Guid inspectionId, CancellationToken cancellationToken)
    {
        var detail = Guard.Found(await data.InspectionAsync(inspectionId, cancellationToken).ConfigureAwait(false), "Inspection", inspectionId);
        await DemandAnyAsync(detail.Inspection.UnitId, cancellationToken, PermissionCatalog.MaintenanceRecord, PermissionCatalog.MaintenanceManage, PermissionCatalog.StockView, PermissionCatalog.ReconciliationRecord)
            .ConfigureAwait(false);
        return detail;
    }

    public async Task<VerificationDetail> VerificationAsync(Guid verificationId, CancellationToken cancellationToken)
    {
        var detail = Guard.Found(await data.VerificationAsync(verificationId, cancellationToken).ConfigureAwait(false), "Verification", verificationId);
        await DemandAnyAsync(detail.Verification.UnitId, cancellationToken, PermissionCatalog.ReconciliationRecord, PermissionCatalog.StockView).ConfigureAwait(false);
        return detail;
    }

    /// <summary>Printable HTML count sheet for a verification. An open blind-count verification always hides book quantities.</summary>
    public async Task<string> VerificationCountSheetHtmlAsync(Guid verificationId, bool? blind, CancellationToken cancellationToken)
    {
        var detail = Guard.Found(await data.VerificationAsync(verificationId, cancellationToken).ConfigureAwait(false), "Verification", verificationId);
        await DemandAnyAsync(detail.Verification.UnitId, cancellationToken, PermissionCatalog.ReconciliationRecord, PermissionCatalog.StockView).ConfigureAwait(false);
        var effectiveBlind = detail.IsBlindCount && detail.Verification.StatusCode == VerificationStatuses.Open
            ? true
            : blind ?? detail.IsBlindCount;
        var sheet = Guard.Found(await data.VerificationCountSheetAsync(verificationId, effectiveBlind, cancellationToken).ConfigureAwait(false), "Verification", verificationId);
        return VerificationDocuments.RenderCountSheet(sheet.Detail, sheet.UnitName, sheet.StoreName, sheet.Lines, effectiveBlind, sheet.MemberNames);
    }

    /// <summary>Printable HTML checklist for an inspection (INS-…).</summary>
    public async Task<string> InspectionChecklistHtmlAsync(Guid inspectionId, CancellationToken cancellationToken)
    {
        var detail = Guard.Found(await data.InspectionAsync(inspectionId, cancellationToken).ConfigureAwait(false), "Inspection", inspectionId);
        await DemandAnyAsync(detail.Inspection.UnitId, cancellationToken, PermissionCatalog.MaintenanceRecord, PermissionCatalog.MaintenanceManage, PermissionCatalog.StockView)
            .ConfigureAwait(false);
        var sheet = Guard.Found(await data.InspectionChecklistAsync(inspectionId, cancellationToken).ConfigureAwait(false), "Inspection", inspectionId);
        return InspectionDocuments.RenderChecklist(sheet.Detail, sheet.UnitName, sheet.InspectionTypeName, sheet.StoreName, sheet.Template, sheet.SerialNumbers);
    }

    /// <summary>Printable HTML record of a training firing, with the inspection and cleaning before issue and after return.</summary>
    public async Task<string> FiringRecordHtmlAsync(Guid firingId, CancellationToken cancellationToken)
    {
        var record = Guard.Found(await data.FiringRecordAsync(firingId, cancellationToken).ConfigureAwait(false), "Training firing", firingId);
        await DemandAnyAsync(record.Firing.UnitId, cancellationToken, PermissionCatalog.TrainingRecord, PermissionCatalog.StockView).ConfigureAwait(false);
        return InspectionDocuments.RenderFiringRecord(record);
    }

    /// <summary>
    /// Lists Annex C observations and Annex E monthly review actions with evidence counts and reopen history.
    /// Readers with reconciliation, stock or audit rights see the unit's rows; an owner without those rights sees their own assigned items.
    /// </summary>
    public async Task<IReadOnlyList<ReviewActionListItem>> ReviewActionsAsync(
        Guid unitId, string? kindCode, string? statusFilter, string? reviewMonth, CancellationToken cancellationToken)
    {
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        var me = await identity.FindUserAsync(user, cancellationToken).ConfigureAwait(false);
        var canReadAll = false;
        try
        {
            await DemandAnyAsync(unitId, cancellationToken, PermissionCatalog.ReconciliationRecord, PermissionCatalog.StockView, PermissionCatalog.AuditView).ConfigureAwait(false);
            canReadAll = true;
        }
        catch (AccessDeniedException) when (me?.PersonId is not null)
        {
            // Owner fallback: filter strictly to rows assigned to the signed-in person.
        }

        var rows = await data.ReviewActionsAsync(unitId, kindCode, reviewMonth, cancellationToken).ConfigureAwait(false);
        if (!canReadAll)
        {
            rows = [.. rows.Where(r => r.OwnerPersonId == me!.PersonId)];
        }

        if (!string.IsNullOrWhiteSpace(statusFilter))
        {
            rows = [.. rows.Where(r =>
                string.Equals(r.ObservationState, statusFilter, StringComparison.OrdinalIgnoreCase)
                || string.Equals(r.StatusCode, statusFilter, StringComparison.OrdinalIgnoreCase))];
        }

        if (rows.Count == 0)
        {
            return rows;
        }

        var evidence = await evidenceStore.ListByActionsAsync([.. rows.Select(r => r.Id)], cancellationToken).ConfigureAwait(false);
        return [.. rows.Select(r => r with { EvidenceCount = evidence.TryGetValue(r.Id, out var files) ? files.Count : 0 })];
    }

    public async Task<IReadOnlyList<ApprovalRuleListItem>> ApprovalRulesAsync(CancellationToken cancellationToken)
    {
        await access.DemandInstallationWideAsync(PermissionCatalog.ApprovalRuleManage, cancellationToken).ConfigureAwait(false);
        return await data.ApprovalRulesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A request with its steps: readable by approvers of the request's unit and by its maker.</summary>
    public async Task<ApprovalRequestDetail> ApprovalRequestAsync(Guid requestId, CancellationToken cancellationToken)
    {
        var detail = Guard.Found(await data.ApprovalRequestAsync(requestId, cancellationToken).ConfigureAwait(false), "Approval request", requestId);
        var me = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        if (detail.Request.MakerUserId != me)
        {
            await access.DemandAsync(PermissionCatalog.ApprovalDecide, detail.Request.ScopeUnitId, cancellationToken).ConfigureAwait(false);
        }

        return detail;
    }

    private async Task DemandAnyAsync(Guid unitId, CancellationToken cancellationToken, params string[] permissions)
    {
        for (var i = 0; ; i++)
        {
            try
            {
                await access.DemandAsync(permissions[i], unitId, cancellationToken).ConfigureAwait(false);
                return;
            }
            catch (AccessDeniedException) when (i < permissions.Length - 1)
            {
                // the next permission may also grant this read
            }
        }
    }
}
