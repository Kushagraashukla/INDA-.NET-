using System.Linq.Expressions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Queries;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Personnel;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence.DataAccess;

/// <summary>
/// Paged, projected, no-tracking list queries. Sorting accepts only the keys listed per query
/// (anything else is a 400), so no client text reaches the SQL; filters are parameters.
/// </summary>
internal sealed class ListQueryData(InventoryDbContext db) : IListQueryData
{
    public async Task<Page<UserListItem>> UsersAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        var query = db.Users.AsNoTracking().Where(u => !u.IsSystem);
        if (Text(filter.Search) is { } search)
        {
            query = query.Where(u => u.Username.Contains(search) || u.DisplayName.Contains(search));
        }

        if (Text(filter.Status) is { } status)
        {
            query = query.Where(u => u.StatusCode == status);
        }

        return await PageAsync(query, page, new() { ["username"] = u => u.Username, ["displayName"] = u => u.DisplayName, ["lastLoginAt"] = u => u.LastLoginAt! },
            u => new UserListItem(u.Id, u.Username, u.DisplayName, u.PersonId, u.StatusCode, u.MustChangePassword, u.LastLoginAt, u.LockoutUntilAt), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Page<RoleListItem>> RolesAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        var query = db.Roles.AsNoTracking();
        if (Text(filter.Search) is { } search)
        {
            query = query.Where(r => r.RoleCode.Contains(search) || r.Name.Contains(search));
        }

        var roles = await PageAsync(query, page, new() { ["roleCode"] = r => r.RoleCode, ["name"] = r => r.Name },
            r => new { r.Id, r.RoleCode, r.Name, r.Description, r.IsSystem, r.IsActive, r.PortalCode }, cancellationToken).ConfigureAwait(false);
        var ids = roles.Items.Select(r => r.Id).ToList();
        var permissions = (await (from rp in db.RolePermissions.AsNoTracking()
                                  join p in db.Permissions.AsNoTracking() on rp.PermissionId equals p.Id
                                  where ids.Contains(rp.RoleId)
                                  select new { rp.RoleId, p.PermissionCode }).ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToLookup(x => x.RoleId, x => x.PermissionCode);
        return new Page<RoleListItem>(
            [.. roles.Items.Select(r => new RoleListItem(r.Id, r.RoleCode, r.Name, r.Description, r.IsSystem, r.IsActive, [.. permissions[r.Id].Order(StringComparer.Ordinal)], r.PortalCode))],
            roles.Total, roles.Skip, roles.Take);
    }

    public async Task<IReadOnlyList<PermissionListItem>> PermissionsAsync(CancellationToken cancellationToken) =>
        await db.Permissions.AsNoTracking().OrderBy(p => p.PermissionCode)
            .Select(p => new PermissionListItem(p.PermissionCode, p.ModuleCode, p.Description)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<RoleGrantListItem>> RoleGrantsAsync(Guid userId, CancellationToken cancellationToken) =>
        await (from ur in db.UserRoles.AsNoTracking()
               join r in db.Roles.AsNoTracking() on ur.RoleId equals r.Id
               where ur.UserId == userId
               orderby ur.ValidFrom
               select new RoleGrantListItem(ur.Id, ur.UserId, ur.RoleId, r.RoleCode, ur.ScopeUnitId, ur.IncludeSubunits, ur.ValidFrom, ur.ValidTo))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<LevelTypeListItem>> LevelTypesAsync(CancellationToken cancellationToken) =>
        await db.LevelTypes.AsNoTracking().OrderBy(l => l.RankOrder)
            .Select(l => new LevelTypeListItem(l.Id, l.LevelCode, l.Name, l.RankOrder, l.IsActive)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<UnitListItem>> UnitsAsync(CancellationToken cancellationToken) =>
        await db.Units.AsNoTracking().OrderBy(u => u.UnitCode)
            .Select(u => new UnitListItem(u.Id, u.ParentUnitId, u.LevelTypeId, u.UnitCode, u.Name, u.ShortName, u.IsActive)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<LocationListItem>> LocationsAsync(CancellationToken cancellationToken) =>
        await db.Locations.AsNoTracking().OrderBy(l => l.LocationCode)
            .Select(l => new LocationListItem(l.Id, l.LocationCode, l.Name, l.ResponsibleUnitId, l.IsActive)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<CategoryListItem>> CategoriesAsync(CancellationToken cancellationToken) =>
        await db.ItemCategories.AsNoTracking().OrderBy(c => c.SortOrder).ThenBy(c => c.CategoryCode)
            .Select(c => new CategoryListItem(c.Id, c.ParentCategoryId, c.CategoryCode, c.Name, c.SortOrder, c.IsActive, c.AssignmentModeCode)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<Page<ItemTypeListItem>> ItemTypesAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        var query = db.ItemTypes.AsNoTracking();
        if (Text(filter.Search) is { } search)
        {
            query = query.Where(t => t.ItemCode.Contains(search) || t.Nomenclature.Contains(search));
        }

        if (Text(filter.Kind) is { } mode)
        {
            query = query.Where(t => t.TrackingModeCode == mode);
        }

        return await PageAsync(query, page, new() { ["itemCode"] = t => t.ItemCode, ["nomenclature"] = t => t.Nomenclature },
            t => new ItemTypeListItem(t.Id, t.CategoryId, t.ItemCode, t.Nomenclature, t.TrackingModeCode, t.IsLotTracked, t.IsConsumable, t.IsControlled, t.IsActive, t.TrackingModeCode == TrackingModes.Serialized ? t.SerialPolicyCode : SerialPolicies.None),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<Page<StoreListItem>> StoresAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        var units = await SubtreeAsync(filter, cancellationToken).ConfigureAwait(false);
        return await PageAsync(db.Stores.AsNoTracking().Where(s => units.Contains(s.UnitId)), page,
            new() { ["storeCode"] = s => s.StoreCode, ["name"] = s => s.Name },
            s => new StoreListItem(s.Id, s.StoreCode, s.Name, s.UnitId, s.LocationId, s.CustodianAppointmentId, s.IsActive), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Page<AppointmentListItem>> AppointmentsAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        var units = await SubtreeAsync(filter, cancellationToken).ConfigureAwait(false);
        return await PageAsync(db.Appointments.AsNoTracking().Where(a => units.Contains(a.UnitId)), page,
            new() { ["appointmentCode"] = a => a.AppointmentCode, ["title"] = a => a.Title },
            a => new AppointmentListItem(a.Id, a.UnitId, a.AppointmentCode, a.Title, a.IsActive), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Persons with a posting to the unit (or a sub-unit) that is current on the given date (default today).</summary>
    public async Task<Page<PersonListItem>> PersonnelAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        var units = await SubtreeAsync(filter, cancellationToken).ConfigureAwait(false);
        var onDate = DateOnly.FromDateTime(filter.To ?? DateTime.UtcNow);
        // One row per person. A posting that ended today because a new one of the same kind started today (a transfer)
        // no longer counts; the posted unit is preferred over an attachment.
        var current = db.Postings.AsNoTracking().Where(x => units.Contains(x.UnitId) && x.FromDate <= onDate
            && (x.ToDate == null || (x.ToDate >= onDate && !db.Postings.Any(n => n.PersonId == x.PersonId && n.Id != x.Id && n.PostingTypeCode == x.PostingTypeCode && n.ToDate == null && n.FromDate == x.ToDate))));
        var query = from p in db.Persons.AsNoTracking()
                    where current.Any(c => c.PersonId == p.Id)
                    select new PersonRow
                    {
                        Person = p,
                        UnitId = current.Where(c => c.PersonId == p.Id).OrderByDescending(c => c.PostingTypeCode == Domain.Modules.Personnel.PostingTypes.Posted)
                            .ThenByDescending(c => c.FromDate).ThenByDescending(c => c.Id).Select(c => c.UnitId).FirstOrDefault(),
                    };
        if (Text(filter.Search) is { } search)
        {
            query = query.Where(r => r.Person.PersonnelNumber.Contains(search) || r.Person.FullName.Contains(search));
        }

        if (Text(filter.Status) is { } status)
        {
            query = query.Where(r => r.Person.StatusCode == status);
        }

        return await PageAsync(query, page, new() { ["personnelNumber"] = r => r.Person.PersonnelNumber, ["fullName"] = r => r.Person.FullName },
            r => new PersonListItem(r.Person.Id, r.Person.PersonnelNumber, r.Person.FullName, r.Person.RankValueId, r.Person.StatusCode, r.UnitId,
                db.ApprovalRequests.Where(a => a.SubjectType == Domain.Modules.Approvals.ApprovalSubjects.Person && a.SubjectId == r.Person.Id)
                    .OrderByDescending(a => a.SubmittedAt).ThenByDescending(a => a.Id).Select(a => a.StatusCode).FirstOrDefault()), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Page<DocumentListItem>> DocumentsAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        var units = await SubtreeAsync(filter, cancellationToken).ConfigureAwait(false);
        var query = db.Documents.AsNoTracking().Where(d => units.Contains(d.UnitId));
        if (Text(filter.Status) is { } status)
        {
            query = query.Where(d => d.StatusCode == status);
        }

        if (Text(filter.Kind) is { } kind)
        {
            query = query.Where(d => d.DocumentKindCode == kind);
        }

        if (Text(filter.Search) is { } search)
        {
            query = query.Where(d => d.DocumentNumber.Contains(search));
        }

        if (filter.From is { } from)
        {
            query = query.Where(d => d.EffectiveAt >= from);
        }

        if (filter.To is { } to)
        {
            query = query.Where(d => d.EffectiveAt <= to);
        }

        return await PageAsync(query, page, new() { ["effectiveAt"] = d => d.EffectiveAt, ["documentNumber"] = d => d.DocumentNumber, ["createdAt"] = d => d.CreatedAt },
            d => new DocumentListItem(d.Id, d.DocumentKindCode, d.DocumentNumber, d.UnitId, d.StatusCode, d.EffectiveAt, d.MakerUserId, d.PostedAt, d.FromStoreId, d.ToStoreId, d.ReversesDocumentId,
                db.Users.Where(u => u.Id == d.MakerUserId).Select(u => u.DisplayName).FirstOrDefault()),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<DocumentDetail?> DocumentAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var d = await db.Documents.AsNoTracking().FirstOrDefaultAsync(x => x.Id == documentId, cancellationToken).ConfigureAwait(false);
        if (d is null)
        {
            return null;
        }

        var lines = await db.DocumentLines.AsNoTracking().Where(l => l.DocumentId == documentId).OrderBy(l => l.LineNo)
            .Select(l => new DocumentLineItem(l.Id, l.LineNo, l.ItemTypeId, l.SerializedItemId, l.LotId, l.Quantity, l.PersonId, l.TeamId, l.RelatedLineId,
                l.QuantityReturned, l.QuantityExpended, l.CasesDeposited, l.LineRemarks))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new DocumentDetail(
            new DocumentListItem(d.Id, d.DocumentKindCode, d.DocumentNumber, d.UnitId, d.StatusCode, d.EffectiveAt, d.MakerUserId, d.PostedAt, d.FromStoreId, d.ToStoreId, d.ReversesDocumentId,
                await db.Users.AsNoTracking().Where(u => u.Id == d.MakerUserId).Select(u => u.DisplayName).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false)),
            d.Remarks, d.SourceReference, d.AuthorityReference, d.ApprovalRequestId, lines, d.PresenceCode, d.DispatchDocumentId,
            d.AcknowledgedByUserId is null ? null
                : await db.Users.AsNoTracking().Where(u => u.Id == d.AcknowledgedByUserId).Select(u => u.DisplayName).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false),
            d.AcknowledgedAt);
    }

    public async Task<Page<AssignmentListItem>> AssignmentsAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        var units = await SubtreeAsync(filter, cancellationToken).ConfigureAwait(false);
        var query = db.Assignments.AsNoTracking().Where(a => units.Contains(a.UnitId));
        if (Text(filter.Status) is { } status)
        {
            query = query.Where(a => a.StatusCode == status);
        }

        if (Text(filter.Kind) is { } kind)
        {
            query = query.Where(a => a.AssignmentTypeCode == kind);
        }

        return await PageAsync(query, page, new() { ["startDate"] = a => a.StartDate, ["assignmentNumber"] = a => a.AssignmentNumber },
            a => new AssignmentListItem(a.Id, a.AssignmentNumber, a.AssignmentTypeCode, a.PersonId, a.TeamId, a.UnitId, a.IssueDocumentId, a.StartDate, a.ExpectedEndDate, a.StatusCode,
                db.Persons.Where(p => p.Id == a.PersonId).Select(p => p.FullName + " (" + p.PersonnelNumber + ")").FirstOrDefault()),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<Page<PeriodListItem>> PeriodsAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        var units = await SubtreeAsync(filter, cancellationToken).ConfigureAwait(false);
        var query = db.AccountingPeriods.AsNoTracking().Where(p => units.Contains(p.UnitId));
        if (Text(filter.Status) is { } status)
        {
            query = query.Where(p => p.StatusCode == status);
        }

        return await PageAsync(query, page, new() { ["startDate"] = p => p.StartDate },
            p => new PeriodListItem(p.Id, p.UnitId, p.StartDate, p.EndDate, p.StatusCode, p.ClosedAt), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Page<ApprovalRequestListItem>> ApprovalRequestsAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        var units = await SubtreeAsync(filter, cancellationToken).ConfigureAwait(false);
        var query = db.ApprovalRequests.AsNoTracking().Where(r => units.Contains(r.ScopeUnitId));
        if (Text(filter.Status) is { } status)
        {
            query = query.Where(r => r.StatusCode == status);
        }

        if (Text(filter.Kind) is { } action)
        {
            query = query.Where(r => r.ActionCode == action);
        }

        return await PageAsync(query, page, new() { ["submittedAt"] = r => r.SubmittedAt },
            r => new ApprovalRequestListItem(r.Id, r.ActionCode, r.SubjectType, r.SubjectId, r.SubjectReference, r.ScopeUnitId, r.MakerUserId, r.StatusCode, r.SubmittedAt, r.CompletedAt,
                db.Users.Where(u => u.Id == r.MakerUserId).Select(u => u.DisplayName).FirstOrDefault(),
                db.PermanentIssues.Any(p => (p.DemandId == r.SubjectId || p.Id == r.SubjectId) && p.IsUrgent && p.StageCode != Inventory.Domain.Modules.Demands.PermanentIssueStages.Closed && p.StageCode != Inventory.Domain.Modules.Demands.PermanentIssueStages.Cancelled && p.StageCode != Inventory.Domain.Modules.Demands.PermanentIssueStages.Expired)),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<Page<InspectionListItem>> InspectionsAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        var units = await SubtreeAsync(filter, cancellationToken).ConfigureAwait(false);
        var query = db.Inspections.AsNoTracking().Where(i => units.Contains(i.UnitId));
        if (Text(filter.Status) is { } status)
        {
            query = query.Where(i => i.StatusCode == status);
        }

        return await PageAsync(query, page, new() { ["inspectedAt"] = i => i.InspectedAt, ["inspectionNumber"] = i => i.InspectionNumber },
            i => new InspectionListItem(i.Id, i.InspectionNumber, i.InspectionTypeId, i.UnitId, i.StoreId, i.InspectedAt, i.StatusCode), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Page<DefectListItem>> DefectsAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        var query = db.Defects.AsNoTracking();
        if (Text(filter.Status) is { } status)
        {
            query = query.Where(d => d.StatusCode == status);
        }

        return await PageAsync(query, page, new() { ["detectedAt"] = d => d.DetectedAt, ["defectNumber"] = d => d.DefectNumber },
            d => new DefectListItem(d.Id, d.DefectNumber, d.SerializedItemId, d.Description, d.DetectedAt, d.SourceCode, d.CaseId, d.StatusCode), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Page<CaseListItem>> CasesAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        var query = db.MaintenanceCases.AsNoTracking();
        if (Text(filter.Status) is { } status)
        {
            query = query.Where(c => c.StatusCode == status);
        }

        return await PageAsync(query, page, new() { ["openedAt"] = c => c.OpenedAt, ["caseNumber"] = c => c.CaseNumber },
            c => new CaseListItem(c.Id, c.CaseNumber, c.SerializedItemId, c.OpenedAt, c.StatusCode, c.ClosedAt), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Page<FiringListItem>> FiringsAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        var units = await SubtreeAsync(filter, cancellationToken).ConfigureAwait(false);
        var query = db.TrainingFirings.AsNoTracking().Where(f => units.Contains(f.UnitId));
        if (Text(filter.Status) is { } status)
        {
            query = query.Where(f => f.StatusCode == status);
        }

        return await PageAsync(query, page, new() { ["firingNumber"] = f => f.FiringNumber, ["trainingDate"] = f => f.TrainingDate },
            f => new FiringListItem(f.Id, f.FiringNumber, f.UnitId, f.TrainingDate, f.Purpose, f.AuthorityReference, f.StatusCode, f.IssuedQuantity, f.ExpendedQuantity, f.ReturnedQuantity, f.PreInspectionId, f.PreCleaningId, f.PostInspectionId, f.PostCleaningId),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<Page<PrivateArmListItem>> PrivateArmsAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        var units = await SubtreeAsync(filter, cancellationToken).ConfigureAwait(false);
        var query = db.PrivateArms.AsNoTracking().Where(a => units.Contains(a.UnitId));
        if (Text(filter.Status) is { } status)
        {
            query = query.Where(a => a.StatusCode == status);
        }

        return await PageAsync(query, page, new() { ["armNumber"] = a => a.ArmNumber, ["registeredAt"] = a => a.RegisteredAt },
            a => new PrivateArmListItem(
                a.Id, a.ArmNumber, a.UnitId, db.Persons.Where(p => p.Id == a.OwnerPersonId).Select(p => p.FullName).FirstOrDefault() ?? string.Empty, a.Description, a.SerialNumber, a.StatusCode,
                db.PrivateArmMovements.Where(m => m.PrivateArmId == a.Id).OrderByDescending(m => m.MovedAt).ThenByDescending(m => m.Id).Select(m => m.KindCode).FirstOrDefault() == "DEPOSIT"),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<Page<HandoverListItem>> HandoversAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        var units = await SubtreeAsync(filter, cancellationToken).ConfigureAwait(false);
        var query = db.Handovers.AsNoTracking().Where(h => units.Contains(h.UnitId));
        if (Text(filter.Status) is { } status)
        {
            query = query.Where(h => h.StatusCode == status);
        }

        return await PageAsync(query, page, new() { ["initiatedAt"] = h => h.InitiatedAt, ["handoverNumber"] = h => h.HandoverNumber },
            h => new HandoverListItem(
                h.Id, h.HandoverNumber, h.UnitId, db.Appointments.Where(a => a.Id == h.AppointmentId).Select(a => a.Title).FirstOrDefault() ?? string.Empty,
                db.Persons.Where(p => p.Id == h.OutgoingPersonId).Select(p => p.FullName).FirstOrDefault() ?? string.Empty,
                db.Persons.Where(p => p.Id == h.IncomingPersonId).Select(p => p.FullName).FirstOrDefault() ?? string.Empty, h.StatusCode, h.InitiatedAt, h.VerificationId),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<Page<VerificationListItem>> VerificationsAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        var units = await SubtreeAsync(filter, cancellationToken).ConfigureAwait(false);
        var query = db.Verifications.AsNoTracking().Where(v => units.Contains(v.UnitId));
        if (Text(filter.Status) is { } status)
        {
            query = query.Where(v => v.StatusCode == status);
        }

        return await PageAsync(query, page, new() { ["startedAt"] = v => v.StartedAt },
            v => new VerificationListItem(v.Id, v.VerificationNumber, v.UnitId, v.StoreId, v.StartedAt, v.CompletedAt, v.StatusCode), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Page<DiscrepancyListItem>> DiscrepanciesAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        var units = await SubtreeAsync(filter, cancellationToken).ConfigureAwait(false);
        var query = db.Discrepancies.AsNoTracking().Where(d => units.Contains(d.UnitId));
        if (Text(filter.Status) is { } status)
        {
            query = query.Where(d => d.StatusCode == status);
        }

        if (Text(filter.Kind) is { } kind)
        {
            query = query.Where(d => d.DiscrepancyTypeCode == kind);
        }

        return await PageAsync(query, page, new() { ["detectedAt"] = d => d.DetectedAt, ["discrepancyNumber"] = d => d.DiscrepancyNumber },
            d => new DiscrepancyListItem(d.Id, d.DiscrepancyNumber, d.DiscrepancyTypeCode, d.UnitId, d.StoreId, d.ItemTypeId, d.SerializedItemId, d.QuantityDifference, d.DetectedAt, d.StatusCode, d.ResolutionCode),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<Page<AuditListItem>> AuditEntriesAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        var query = db.AuditEntries.AsNoTracking();
        if (Text(filter.Kind) is { } table)
        {
            query = query.Where(a => a.TableName == table);
        }

        if (Text(filter.Search) is { } record)
        {
            query = query.Where(a => a.RecordId == record);
        }

        if (filter.UserId is { } user)
        {
            query = query.Where(a => a.ActorUserId == user);
        }

        if (filter.From is { } from)
        {
            query = query.Where(a => a.OccurredAt >= from);
        }

        if (filter.To is { } to)
        {
            query = query.Where(a => a.OccurredAt <= to);
        }

        return await PageAsync(query, page with { Sort = page.Sort ?? "entryId", Descending = page.Sort is null || page.Descending },
            new() { ["entryId"] = a => a.EntryId },
            a => new AuditListItem(a.EntryId, a.OccurredAt, a.ActorUserId, a.ActorUsername, a.ActionCode, a.TableName, a.RecordId, a.ChangesJson, a.Reason), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Page<SecurityEventListItem>> SecurityEventsAsync(ListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        var query = db.SecurityEvents.AsNoTracking();
        if (Text(filter.Kind) is { } type)
        {
            query = query.Where(e => e.EventTypeCode == type);
        }

        if (filter.UserId is { } user)
        {
            query = query.Where(e => e.UserId == user);
        }

        if (filter.From is { } from)
        {
            query = query.Where(e => e.OccurredAt >= from);
        }

        if (filter.To is { } to)
        {
            query = query.Where(e => e.OccurredAt <= to);
        }

        return await PageAsync(query, page with { Sort = page.Sort ?? "eventId", Descending = page.Sort is null || page.Descending },
            new() { ["eventId"] = e => e.EventId },
            e => new SecurityEventListItem(e.EventId, e.OccurredAt, e.EventTypeCode, e.UserId, e.Username, e.DetailsJson), cancellationToken).ConfigureAwait(false);
    }

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Applies the whitelisted sort (default: the first key), counts, pages and projects.</summary>
    private static async Task<Page<TResult>> PageAsync<TSource, TResult>(
        IQueryable<TSource> query,
        PageRequest page,
        Dictionary<string, Expression<Func<TSource, object>>> sorts,
        Expression<Func<TSource, TResult>> projection,
        CancellationToken cancellationToken)
    {
        var key = page.Sort ?? sorts.Keys.First();
        if (!sorts.TryGetValue(key, out var sort))
        {
            throw new BusinessRuleException("list.sort", $"Sort by one of: {string.Join(", ", sorts.Keys)}.");
        }

        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var ordered = page.Descending ? query.OrderByDescending(sort) : query.OrderBy(sort);
        var items = await ordered.Skip(page.Skip).Take(page.Take).Select(projection).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new Page<TResult>(items, total, page.Skip, page.Take);
    }

    /// <summary>The selected unit and all its sub-units (the hierarchy is small; walked in memory).</summary>
    private async Task<List<Guid>> SubtreeAsync(ListFilter filter, CancellationToken cancellationToken)
    {
        var root = filter.UnitId ?? throw new BusinessRuleException("list.unit", "Select a unit.");
        var children = (await db.Units.AsNoTracking().Where(u => u.ParentUnitId != null).Select(u => new { u.Id, u.ParentUnitId }).ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToLookup(u => u.ParentUnitId!.Value, u => u.Id);
        var result = new List<Guid> { root };
        for (var i = 0; i < result.Count; i++)
        {
            result.AddRange(children[result[i]]);
        }

        return result;
    }

    private sealed class PersonRow
    {
        public required Person Person { get; init; }

        public Guid UnitId { get; init; }
    }
}
