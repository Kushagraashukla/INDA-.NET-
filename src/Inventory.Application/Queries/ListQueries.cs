using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;

namespace Inventory.Application.Queries;

/// <summary>Paging and sorting of a list. <see cref="Sort"/> must be one of the list's sort keys.</summary>
public sealed record PageRequest(int Skip = 0, int Take = PageRequest.DefaultTake, string? Sort = null, bool Descending = false)
{
    public const int DefaultTake = 50;
    public const int MaxTake = 200;
}

/// <summary>Optional filters; each list uses the ones that apply to it.</summary>
public sealed record ListFilter(
    Guid? UnitId = null,
    string? Status = null,
    string? Kind = null,
    string? Search = null,
    DateTime? From = null,
    DateTime? To = null,
    Guid? UserId = null);

public sealed record Page<T>(IReadOnlyList<T> Items, int Total, int Skip, int Take);

public sealed record UserListItem(Guid Id, string Username, string DisplayName, Guid? PersonId, string StatusCode, bool MustChangePassword, DateTime? LastLoginAt, DateTime? LockoutUntilAt);

public sealed record RoleListItem(Guid Id, string RoleCode, string Name, string? Description, bool IsSystem, bool IsActive, IReadOnlyList<string> Permissions, string? PortalCode = null);

public sealed record PermissionListItem(string PermissionCode, string ModuleCode, string Description);

public sealed record RoleGrantListItem(Guid Id, Guid UserId, Guid RoleId, string RoleCode, Guid ScopeUnitId, bool IncludeSubunits, DateOnly ValidFrom, DateOnly? ValidTo);

public sealed record LevelTypeListItem(Guid Id, string LevelCode, string Name, int RankOrder, bool IsActive);

public sealed record UnitListItem(Guid Id, Guid? ParentUnitId, Guid LevelTypeId, string UnitCode, string Name, string? ShortName, bool IsActive);

public sealed record LocationListItem(Guid Id, string LocationCode, string Name, Guid? ResponsibleUnitId, bool IsActive);

public sealed record StoreListItem(Guid Id, string StoreCode, string Name, Guid UnitId, Guid LocationId, Guid? CustodianAppointmentId, bool IsActive);

public sealed record AppointmentListItem(Guid Id, Guid UnitId, string AppointmentCode, string Title, bool IsActive);

/// <summary><see cref="RegistrationStatus"/> is the latest verification of the record (null when none was needed).</summary>
public sealed record PersonListItem(Guid Id, string PersonnelNumber, string FullName, Guid? RankValueId, string StatusCode, Guid? PostedUnitId, string? RegistrationStatus = null);

public sealed record CategoryListItem(Guid Id, Guid? ParentCategoryId, string CategoryCode, string Name, int SortOrder, bool IsActive, string AssignmentModeCode = "EITHER");

public sealed record ItemTypeListItem(Guid Id, Guid CategoryId, string ItemCode, string Nomenclature, string TrackingModeCode, bool IsLotTracked, bool IsConsumable, bool IsControlled, bool IsActive, string SerialPolicyCode = "REQUIRED");

/// <summary><see cref="MakerName"/> is the maker's display name, visible only to readers of the record's unit.</summary>
public sealed record DocumentListItem(Guid Id, string DocumentKindCode, string DocumentNumber, Guid UnitId, string StatusCode, DateTime EffectiveAt, Guid MakerUserId, DateTime? PostedAt, Guid? FromStoreId, Guid? ToStoreId, Guid? ReversesDocumentId, string? MakerName = null);

public sealed record DocumentLineItem(Guid Id, int LineNo, Guid ItemTypeId, Guid? SerializedItemId, Guid? LotId, int Quantity, Guid? PersonId, Guid? TeamId, Guid? RelatedLineId, int? QuantityReturned, int? QuantityExpended, int? CasesDeposited, string? LineRemarks);

/// <summary><see cref="DispatchDocumentId"/> is set on a receipt against a dispatch; <see cref="PresenceCode"/> <c>IN_TRANSIT</c> marks a dispatch.</summary>
public sealed record DocumentDetail(
    DocumentListItem Document, string? Remarks, string? SourceReference, string? AuthorityReference, Guid? ApprovalRequestId, IReadOnlyList<DocumentLineItem> Lines,
    string? PresenceCode = null, Guid? DispatchDocumentId = null, string? AcknowledgedByName = null, DateTime? AcknowledgedAt = null);

public sealed record AssignmentListItem(Guid Id, string AssignmentNumber, string AssignmentTypeCode, Guid? PersonId, Guid? TeamId, Guid UnitId, Guid IssueDocumentId, DateOnly StartDate, DateOnly? ExpectedEndDate, string StatusCode, string? HolderName = null);

public sealed record PeriodListItem(Guid Id, Guid UnitId, DateOnly StartDate, DateOnly EndDate, string StatusCode, DateTime? ClosedAt);

/// <summary><see cref="MakerName"/> is the requester's display name, visible only to approvers of the request's unit.</summary>
public sealed record ApprovalRequestListItem(Guid Id, string ActionCode, string SubjectType, Guid SubjectId, string SubjectReference, Guid ScopeUnitId, Guid MakerUserId, string StatusCode, DateTime SubmittedAt, DateTime? CompletedAt, string? MakerName = null, bool IsUrgent = false);

public sealed record InspectionListItem(Guid Id, string InspectionNumber, Guid InspectionTypeId, Guid UnitId, Guid? StoreId, DateTime InspectedAt, string StatusCode);

public sealed record DefectListItem(Guid Id, string DefectNumber, Guid SerializedItemId, string Description, DateTime DetectedAt, string SourceCode, Guid? CaseId, string StatusCode);

public sealed record FiringListItem(Guid Id, string FiringNumber, Guid UnitId, DateTime TrainingDate, string Purpose, string AuthorityReference, string StatusCode, int? IssuedQuantity, int? ExpendedQuantity, int? ReturnedQuantity, Guid? PreInspectionId = null, Guid? PreCleaningId = null, Guid? PostInspectionId = null, Guid? PostCleaningId = null);

public sealed record PrivateArmListItem(Guid Id, string ArmNumber, Guid UnitId, string OwnerName, string Description, string SerialNumber, string StatusCode, bool IsDeposited);

public sealed record HandoverListItem(Guid Id, string HandoverNumber, Guid UnitId, string AppointmentTitle, string OutgoingName, string IncomingName, string StatusCode, DateTime InitiatedAt, Guid? VerificationId);

public sealed record CaseListItem(Guid Id, string CaseNumber, Guid SerializedItemId, DateTime OpenedAt, string StatusCode, DateTime? ClosedAt);

public sealed record VerificationListItem(Guid Id, string VerificationNumber, Guid UnitId, Guid? StoreId, DateTime StartedAt, DateTime? CompletedAt, string StatusCode);

public sealed record DiscrepancyListItem(Guid Id, string DiscrepancyNumber, string DiscrepancyTypeCode, Guid UnitId, Guid? StoreId, Guid ItemTypeId, Guid? SerializedItemId, int QuantityDifference, DateTime DetectedAt, string StatusCode, string? ResolutionCode);

public sealed record AuditListItem(long EntryId, DateTime OccurredAt, Guid? ActorUserId, string ActorUsername, string ActionCode, string TableName, string RecordId, string ChangesJson, string? Reason);

public sealed record SecurityEventListItem(long EventId, DateTime OccurredAt, string EventTypeCode, Guid? UserId, string? Username, string? DetailsJson);

/// <summary>Read-only list queries (AsNoTracking, projected, paged). Unit filters include the unit's sub-units.</summary>
public interface IListQueryData
{
    Task<Page<UserListItem>> UsersAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken);

    Task<Page<RoleListItem>> RolesAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken);

    Task<IReadOnlyList<PermissionListItem>> PermissionsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<RoleGrantListItem>> RoleGrantsAsync(Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<LevelTypeListItem>> LevelTypesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<UnitListItem>> UnitsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<LocationListItem>> LocationsAsync(CancellationToken cancellationToken);

    Task<Page<StoreListItem>> StoresAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken);

    Task<Page<AppointmentListItem>> AppointmentsAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken);

    Task<Page<PersonListItem>> PersonnelAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken);

    Task<IReadOnlyList<CategoryListItem>> CategoriesAsync(CancellationToken cancellationToken);

    Task<Page<ItemTypeListItem>> ItemTypesAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken);

    Task<Page<DocumentListItem>> DocumentsAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken);

    Task<DocumentDetail?> DocumentAsync(Guid documentId, CancellationToken cancellationToken);

    Task<Page<AssignmentListItem>> AssignmentsAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken);

    Task<Page<PeriodListItem>> PeriodsAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken);

    Task<Page<ApprovalRequestListItem>> ApprovalRequestsAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken);

    Task<Page<InspectionListItem>> InspectionsAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken);

    Task<Page<DefectListItem>> DefectsAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken);

    Task<Page<CaseListItem>> CasesAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken);

    Task<Page<PrivateArmListItem>> PrivateArmsAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken);

    Task<Page<FiringListItem>> FiringsAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken);

    Task<Page<HandoverListItem>> HandoversAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken);

    Task<Page<VerificationListItem>> VerificationsAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken);

    Task<Page<DiscrepancyListItem>> DiscrepanciesAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken);

    Task<Page<AuditListItem>> AuditEntriesAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken);

    Task<Page<SecurityEventListItem>> SecurityEventsAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken);
}

/// <summary>
/// Authorized list queries for the API and the future WPF client. Unit-scoped lists require a unit
/// and the governing permission on it (sub-units included). Provisional read rules (no view
/// permissions exist in the catalogue): reference data (hierarchy, locations, catalogue) is readable
/// by any active user; stock, documents, assignments and periods need <c>inv.stock.view</c>;
/// personnel needs <c>per.manage</c> or <c>asg.manage</c>; approvals need <c>apr.decide</c>;
/// maintenance and reconciliation lists accept their record/manage permissions or <c>inv.stock.view</c>;
/// users, roles and grants need the identity management permissions; audit needs <c>aud.view</c>.
/// </summary>
public sealed class ListQueries(IListQueryData data, IAccessControl access)
{
    public async Task<Page<UserListItem>> UsersAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        await access.DemandInstallationWideAsync(PermissionCatalog.UserManage, cancellationToken).ConfigureAwait(false);
        return await data.UsersAsync(filter, Validate(page), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Page<RoleListItem>> RolesAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        await access.DemandInstallationWideAsync(PermissionCatalog.RoleManage, cancellationToken).ConfigureAwait(false);
        return await data.RolesAsync(filter, Validate(page), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<PermissionListItem>> PermissionsAsync(CancellationToken cancellationToken)
    {
        await access.DemandInstallationWideAsync(PermissionCatalog.RoleManage, cancellationToken).ConfigureAwait(false);
        return await data.PermissionsAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<RoleGrantListItem>> RoleGrantsAsync(Guid userId, CancellationToken cancellationToken)
    {
        await access.DemandInstallationWideAsync(PermissionCatalog.RoleManage, cancellationToken).ConfigureAwait(false);
        return await data.RoleGrantsAsync(userId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<LevelTypeListItem>> LevelTypesAsync(CancellationToken cancellationToken)
    {
        await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        return await data.LevelTypesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<UnitListItem>> UnitsAsync(CancellationToken cancellationToken)
    {
        await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        return await data.UnitsAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<LocationListItem>> LocationsAsync(CancellationToken cancellationToken)
    {
        await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        return await data.LocationsAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<CategoryListItem>> CategoriesAsync(CancellationToken cancellationToken)
    {
        await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        return await data.CategoriesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<Page<ItemTypeListItem>> ItemTypesAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        return await data.ItemTypesAsync(filter, Validate(page), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Page<StoreListItem>> StoresAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        Guard.Rule(filter.UnitId is not null, "list.unit", "Select a unit.");
        try
        {
            // Stores are visible organization-wide to anyone who may view stock (read-only).
            await access.DemandAnywhereAsync(PermissionCatalog.StockView, cancellationToken).ConfigureAwait(false);
        }
        catch (AccessDeniedException)
        {
            await DemandUnitAsync(filter, cancellationToken, PermissionCatalog.OrganizationManage).ConfigureAwait(false);
        }
        return await data.StoresAsync(filter, Validate(page), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Page<AppointmentListItem>> AppointmentsAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        await DemandUnitAsync(filter, cancellationToken, PermissionCatalog.OrganizationManage, PermissionCatalog.PersonnelManage, PermissionCatalog.ApprovalRuleManage).ConfigureAwait(false);
        return await data.AppointmentsAsync(filter, Validate(page), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Page<PersonListItem>> PersonnelAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        await DemandUnitAsync(filter, cancellationToken, PermissionCatalog.PersonnelManage, PermissionCatalog.AssignmentManage, PermissionCatalog.ReconciliationRecord).ConfigureAwait(false);
        return await data.PersonnelAsync(filter, Validate(page), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Page<DocumentListItem>> DocumentsAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        await DemandUnitAsync(filter, cancellationToken, PermissionCatalog.StockView).ConfigureAwait(false);
        return await data.DocumentsAsync(filter, Validate(page), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A document with its lines; needs <c>inv.stock.view</c>, <c>trx.document.create</c>, <c>asg.manage</c> or <c>apr.decide</c> on the document's unit.</summary>
    public async Task<DocumentDetail> DocumentAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var detail = Guard.Found(await data.DocumentAsync(documentId, cancellationToken).ConfigureAwait(false), "Document", documentId);
        // Approvers of the unit may read the record they are asked to decide (read-only).
        await DemandAnyAsync([PermissionCatalog.StockView, PermissionCatalog.DocumentCreate, PermissionCatalog.AssignmentManage, PermissionCatalog.ApprovalDecide],
            p => access.DemandAsync(p, detail.Document.UnitId, cancellationToken)).ConfigureAwait(false);
        return detail;
    }

    public async Task<Page<AssignmentListItem>> AssignmentsAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        await DemandUnitAsync(filter, cancellationToken, PermissionCatalog.StockView, PermissionCatalog.AssignmentManage).ConfigureAwait(false);
        return await data.AssignmentsAsync(filter, Validate(page), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Page<PeriodListItem>> PeriodsAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        await DemandUnitAsync(filter, cancellationToken, PermissionCatalog.StockView, PermissionCatalog.PeriodManage).ConfigureAwait(false);
        return await data.PeriodsAsync(filter, Validate(page), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Page<ApprovalRequestListItem>> ApprovalRequestsAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        await DemandUnitAsync(filter, cancellationToken, PermissionCatalog.ApprovalDecide).ConfigureAwait(false);
        return await data.ApprovalRequestsAsync(filter, Validate(page), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Page<InspectionListItem>> InspectionsAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        await DemandUnitAsync(filter, cancellationToken, PermissionCatalog.MaintenanceRecord, PermissionCatalog.MaintenanceManage, PermissionCatalog.StockView).ConfigureAwait(false);
        return await data.InspectionsAsync(filter, Validate(page), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Defects and cases belong to items, not units, so they need an installation-wide maintenance permission.</summary>
    public async Task<Page<DefectListItem>> DefectsAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        await DemandInstallationWideAnyAsync(cancellationToken, PermissionCatalog.MaintenanceRecord, PermissionCatalog.MaintenanceManage).ConfigureAwait(false);
        return await data.DefectsAsync(filter, Validate(page), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Page<CaseListItem>> CasesAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        await DemandInstallationWideAnyAsync(cancellationToken, PermissionCatalog.MaintenanceRecord, PermissionCatalog.MaintenanceManage).ConfigureAwait(false);
        return await data.CasesAsync(filter, Validate(page), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Page<FiringListItem>> FiringsAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        await DemandUnitAsync(filter, cancellationToken, PermissionCatalog.TrainingRecord, PermissionCatalog.StockView).ConfigureAwait(false);
        return await data.FiringsAsync(filter, Validate(page), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Page<PrivateArmListItem>> PrivateArmsAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        await DemandUnitAsync(filter, cancellationToken, PermissionCatalog.PrivateArmsRecord, PermissionCatalog.StockView).ConfigureAwait(false);
        return await data.PrivateArmsAsync(filter, Validate(page), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Page<HandoverListItem>> HandoversAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        await DemandUnitAsync(filter, cancellationToken, PermissionCatalog.ReconciliationRecord, PermissionCatalog.StockView).ConfigureAwait(false);
        return await data.HandoversAsync(filter, Validate(page), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Page<VerificationListItem>> VerificationsAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        await DemandUnitAsync(filter, cancellationToken, PermissionCatalog.ReconciliationRecord, PermissionCatalog.StockView).ConfigureAwait(false);
        return await data.VerificationsAsync(filter, Validate(page), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Page<DiscrepancyListItem>> DiscrepanciesAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        await DemandUnitAsync(filter, cancellationToken, PermissionCatalog.ReconciliationRecord, PermissionCatalog.StockView).ConfigureAwait(false);
        return await data.DiscrepanciesAsync(filter, Validate(page), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Page<AuditListItem>> AuditEntriesAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        await access.DemandInstallationWideAsync(PermissionCatalog.AuditView, cancellationToken).ConfigureAwait(false);
        return await data.AuditEntriesAsync(filter, Validate(page), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Page<SecurityEventListItem>> SecurityEventsAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        await access.DemandInstallationWideAsync(PermissionCatalog.AuditView, cancellationToken).ConfigureAwait(false);
        return await data.SecurityEventsAsync(filter, Validate(page), cancellationToken).ConfigureAwait(false);
    }

    private static PageRequest Validate(PageRequest page)
    {
        Guard.Rule(page.Skip >= 0, "list.skip", "Skip cannot be negative.");
        Guard.Rule(page.Take is > 0 and <= PageRequest.MaxTake, "list.take", $"Take must be between 1 and {PageRequest.MaxTake}.");
        return page;
    }

    private async Task DemandUnitAsync(ListFilter filter, CancellationToken cancellationToken, params string[] permissions)
    {
        Guard.Rule(filter.UnitId is not null, "list.unit", "Select a unit.");
        await DemandAnyAsync(permissions, p => access.DemandAsync(p, filter.UnitId!.Value, cancellationToken)).ConfigureAwait(false);
    }

    private Task DemandInstallationWideAnyAsync(CancellationToken cancellationToken, params string[] permissions) =>
        DemandAnyAsync(permissions, p => access.DemandInstallationWideAsync(p, cancellationToken));

    private static async Task DemandAnyAsync(string[] permissions, Func<string, Task> demand)
    {
        for (var i = 0; ; i++)
        {
            try
            {
                await demand(permissions[i]).ConfigureAwait(false);
                return;
            }
            catch (AccessDeniedException) when (i < permissions.Length - 1)
            {
                // try the next permission that also grants this read
            }
        }
    }
}
