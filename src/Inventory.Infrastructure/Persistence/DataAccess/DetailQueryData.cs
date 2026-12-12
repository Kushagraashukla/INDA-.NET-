using Inventory.Application.Queries;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence.DataAccess;

/// <summary>No-tracking, projected reads for the detail queries.</summary>
internal sealed class DetailQueryData(InventoryDbContext db) : IDetailQueryData
{
    public async Task<IReadOnlyList<ProfileGrant>> ActiveGrantsAsync(Guid userId, DateOnly today, CancellationToken cancellationToken)
    {
        var grants = await (from ur in db.UserRoles.AsNoTracking()
                            join r in db.Roles.AsNoTracking() on ur.RoleId equals r.Id
                            where ur.UserId == userId && r.IsActive && ur.ValidFrom <= today && (ur.ValidTo == null || ur.ValidTo >= today)
                            select new { ur.Id, ur.RoleId, r.RoleCode, r.Name, r.PortalCode, ur.ScopeUnitId, ur.IncludeSubunits, ur.ValidFrom, ur.ValidTo })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var roleIds = grants.Select(g => g.RoleId).Distinct().ToList();
        var permissions = (await (from rp in db.RolePermissions.AsNoTracking()
                                  join p in db.Permissions.AsNoTracking() on rp.PermissionId equals p.Id
                                  where roleIds.Contains(rp.RoleId)
                                  select new { rp.RoleId, p.PermissionCode }).ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToLookup(x => x.RoleId, x => x.PermissionCode);
        return [.. grants.Select(g => new ProfileGrant(g.RoleCode, g.Name, g.ScopeUnitId, g.IncludeSubunits, g.ValidFrom, g.ValidTo, [.. permissions[g.RoleId].Order(StringComparer.Ordinal)], g.Id, g.PortalCode))];
    }

    public async Task<PersonProfileView?> PersonProfileAsync(Guid personId, CancellationToken cancellationToken)
    {
        var person = await db.Persons.AsNoTracking().FirstOrDefaultAsync(p => p.Id == personId, cancellationToken).ConfigureAwait(false);
        if (person is null)
        {
            return null;
        }

        var postings = await (from p in db.Postings.AsNoTracking()
                              join u in db.Units.AsNoTracking() on p.UnitId equals u.Id
                              where p.PersonId == personId
                              orderby p.FromDate descending, p.Id descending
                              select new PostingView(p.UnitId, u.Name, p.PostingTypeCode, p.FromDate, p.ToDate))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var holdings = await (from h in db.Holdings.AsNoTracking()
                              join i in db.ItemTypes.AsNoTracking() on h.ItemTypeId equals i.Id
                              where h.AssignedPersonId == personId
                              orderby i.Nomenclature
                              select new HeldItemView(
                                  h.ItemTypeId, i.ItemCode, i.Nomenclature,
                                  db.SerializedItems.Where(s => s.Id == h.SerializedItemId).Select(s => s.SerialNumber).FirstOrDefault(),
                                  db.Lots.Where(l => l.Id == h.LotId).Select(l => l.LotNumber).FirstOrDefault(),
                                  h.PresenceCode, h.Quantity))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var history = await (from l in db.DocumentLines.AsNoTracking()
                             join d in db.Documents.AsNoTracking() on l.DocumentId equals d.Id
                             join i in db.ItemTypes.AsNoTracking() on l.ItemTypeId equals i.Id
                             where l.PersonId == personId && d.StatusCode == Domain.Modules.Transactions.DocumentStatuses.Posted
                             orderby d.EffectiveAt descending
                             select new CustodyEventView(
                                 d.Id, d.DocumentNumber, d.DocumentKindCode, d.EffectiveAt, i.Nomenclature,
                                 db.SerializedItems.Where(s => s.Id == l.SerializedItemId).Select(s => s.SerialNumber).FirstOrDefault(), l.Quantity))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var request = await db.ApprovalRequests.AsNoTracking()
            .Where(a => a.SubjectType == Domain.Modules.Approvals.ApprovalSubjects.Person && a.SubjectId == personId)
            .OrderByDescending(a => a.SubmittedAt).ThenByDescending(a => a.Id).Select(a => new { a.Id, a.StatusCode })
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        var current = postings.FirstOrDefault(p => p.PostingTypeCode == Domain.Modules.Personnel.PostingTypes.Posted && p.ToDate == null);
        return new PersonProfileView(
            person.Id, person.PersonnelNumber, person.FullName, person.FullNameLocal, person.RankValueId, person.StatusCode, person.Remarks, current?.UnitId,
            request?.StatusCode, request?.Id, postings, holdings, history);
    }

    public async Task<IReadOnlyList<TeamListItem>> TeamsAsync(Guid unitId, CancellationToken cancellationToken)
    {
        var units = await SubtreeAsync(unitId, cancellationToken).ConfigureAwait(false);
        return await db.Teams.AsNoTracking().Where(t => units.Contains(t.UnitId)).OrderBy(t => t.Name)
            .Select(t => new TeamListItem(t.Id, t.UnitId, t.TeamCode, t.Name, t.LeaderPersonId, t.IsActive)).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<InspectionTypeListItem>> InspectionTypesAsync(CancellationToken cancellationToken) =>
        await db.InspectionTypes.AsNoTracking().OrderBy(t => t.Name)
            .Select(t => new InspectionTypeListItem(t.Id, t.TypeCode, t.Name, t.NameLocal, t.FrequencyMonths, t.IsActive)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<TemplateView>> TemplatesAsync(CancellationToken cancellationToken)
    {
        var templates = await db.ChecklistTemplates.AsNoTracking().OrderBy(t => t.Name).ToListAsync(cancellationToken).ConfigureAwait(false);
        var items = (await db.ChecklistItems.AsNoTracking().OrderBy(i => i.ItemNo).ToListAsync(cancellationToken).ConfigureAwait(false)).ToLookup(i => i.TemplateId);
        return [.. templates.Select(t => new TemplateView(t.Id, t.TemplateCode, t.VersionNo, t.InspectionTypeId, t.ItemCategoryId, t.Name, t.StatusCode, t.EffectiveFrom,
            [.. items[t.Id].Select(i => new ChecklistItemView(i.Id, i.ItemNo, i.ParameterText, i.ParameterTextLocal, i.ResponseTypeCode, i.IsMandatory))]))];
    }

    public async Task<IReadOnlyList<ScheduleListItem>> SchedulesAsync(Guid unitId, CancellationToken cancellationToken)
    {
        var units = await SubtreeAsync(unitId, cancellationToken).ConfigureAwait(false);
        return await db.InspectionSchedules.AsNoTracking().Where(s => units.Contains(s.UnitId)).OrderBy(s => s.NextDueDate)
            .Select(s => new ScheduleListItem(s.Id, s.InspectionTypeId, s.UnitId, s.StoreId, s.ItemCategoryId, s.NextDueDate, s.IsActive)).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<InspectionDetail?> InspectionAsync(Guid inspectionId, CancellationToken cancellationToken)
    {
        var i = await db.Inspections.AsNoTracking().FirstOrDefaultAsync(x => x.Id == inspectionId, cancellationToken).ConfigureAwait(false);
        if (i is null)
        {
            return null;
        }

        var items = await db.InspectionItems.AsNoTracking().Where(x => x.InspectionId == inspectionId).ToListAsync(cancellationToken).ConfigureAwait(false);
        var itemIds = items.Select(x => x.Id).ToList();
        var responses = (await db.InspectionResponses.AsNoTracking().Where(r => itemIds.Contains(r.InspectionItemId)).ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToLookup(r => r.InspectionItemId);
        return new InspectionDetail(
            new InspectionListItem(i.Id, i.InspectionNumber, i.InspectionTypeId, i.UnitId, i.StoreId, i.InspectedAt, i.StatusCode),
            i.TemplateId, i.ScheduleId, i.InspectorPersonId, i.SourceReference, i.Remarks, i.ApprovalRequestId,
            [.. items.Select(x => new InspectionItemView(x.Id, x.SerializedItemId, x.LotId, x.ResultCode, x.Remarks,
                [.. responses[x.Id].Select(r => new InspectionResponseView(r.ChecklistItemId, r.ResponseCode, r.ResponseText, r.Remarks))]))]);
    }

    public async Task<VerificationDetail?> VerificationAsync(Guid verificationId, CancellationToken cancellationToken)
    {
        var v = await db.Verifications.AsNoTracking().FirstOrDefaultAsync(x => x.Id == verificationId, cancellationToken).ConfigureAwait(false);
        if (v is null)
        {
            return null;
        }

        var counts = await db.CountLines.AsNoTracking().Where(c => c.VerificationId == verificationId)
            .Select(c => new CountLineView(c.Id, c.ItemTypeId, c.SerializedItemId, c.LotId, c.BookQuantity, c.CountedQuantity, c.Remarks)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var members = await db.VerificationMembers.AsNoTracking().Where(m => m.VerificationId == verificationId)
            .Select(m => new VerificationMemberView(m.PersonId, m.MemberRole)).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new VerificationDetail(new VerificationListItem(v.Id, v.VerificationNumber, v.UnitId, v.StoreId, v.StartedAt, v.CompletedAt, v.StatusCode),
            v.SourceReference, v.Remarks, counts, members);
    }

    public async Task<IReadOnlyList<ApprovalRuleListItem>> ApprovalRulesAsync(CancellationToken cancellationToken)
    {
        var rules = await db.ApprovalRules.AsNoTracking().OrderBy(r => r.ActionCode).ThenBy(r => r.EffectiveFrom).ToListAsync(cancellationToken).ConfigureAwait(false);
        var steps = (await (from s in db.ApprovalRuleSteps.AsNoTracking()
                            join r in db.Roles.AsNoTracking() on s.RequiredRoleId equals r.Id into roles
                            from r in roles.DefaultIfEmpty()
                            orderby s.StepNo
                            select new { s.RuleId, View = new ApprovalRuleStepView(s.StepNo, s.RequiredRoleId, r == null ? null : r.RoleCode, s.RequiredAppointmentId, s.AllowPriorStepApprover, s.StepActionCode) })
            .ToListAsync(cancellationToken).ConfigureAwait(false)).ToLookup(x => x.RuleId, x => x.View);
        return [.. rules.Select(r => new ApprovalRuleListItem(r.Id, r.ActionCode, r.ScopeUnitId, r.IncludeSubunits, r.RequiresApproval, r.EffectiveFrom, r.EffectiveTo, r.Remarks, [.. steps[r.Id]]))];
    }

    public async Task<ApprovalRequestDetail?> ApprovalRequestAsync(Guid requestId, CancellationToken cancellationToken)
    {
        var r = await db.ApprovalRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == requestId, cancellationToken).ConfigureAwait(false);
        if (r is null)
        {
            return null;
        }

        var maker = await db.Users.AsNoTracking().Where(u => u.Id == r.MakerUserId).Select(u => u.DisplayName).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        var steps = await (from s in db.ApprovalRequestSteps.AsNoTracking()
                           where s.RequestId == requestId
                           join role in db.Roles.AsNoTracking() on s.RequiredRoleId equals role.Id into roles
                           from role in roles.DefaultIfEmpty()
                           join u in db.Users.AsNoTracking() on s.DecidedByUserId equals u.Id into users
                           from u in users.DefaultIfEmpty()
                           orderby s.StepNo
                           select new ApprovalStepView(s.StepNo, role == null ? null : role.RoleCode, s.DecisionCode, u == null ? null : u.DisplayName, s.DecidedAt, s.Remarks,
                               s.StepActionCode, role == null ? null : role.Name, role == null ? null : role.PortalCode))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new ApprovalRequestDetail(
            new ApprovalRequestListItem(r.Id, r.ActionCode, r.SubjectType, r.SubjectId, r.SubjectReference, r.ScopeUnitId, r.MakerUserId, r.StatusCode, r.SubmittedAt, r.CompletedAt, maker),
            steps);
    }

    public Task<Guid?> AssignmentUnitAsync(Guid assignmentId, CancellationToken cancellationToken) =>
        db.Assignments.AsNoTracking().Where(a => a.Id == assignmentId).Select(a => (Guid?)a.UnitId).FirstOrDefaultAsync(cancellationToken);

    public Task<Guid?> AssignmentIssueDocumentAsync(Guid assignmentId, CancellationToken cancellationToken) =>
        db.Assignments.AsNoTracking().Where(a => a.Id == assignmentId).Select(a => (Guid?)a.IssueDocumentId).FirstOrDefaultAsync(cancellationToken);

    private async Task<List<Guid>> SubtreeAsync(Guid root, CancellationToken cancellationToken)
    {
        var children = (await db.Units.AsNoTracking().Where(u => u.ParentUnitId != null).Select(u => new { u.Id, u.ParentUnitId }).ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToLookup(u => u.ParentUnitId!.Value, u => u.Id);
        var result = new List<Guid> { root };
        for (var i = 0; i < result.Count; i++)
        {
            result.AddRange(children[result[i]]);
        }

        return result;
    }
}
