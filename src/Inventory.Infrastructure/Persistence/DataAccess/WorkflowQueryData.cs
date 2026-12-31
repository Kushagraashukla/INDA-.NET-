using Inventory.Application.Modules.Demands;
using Inventory.Application.Queries;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Demands;
using Inventory.Domain.Modules.Transactions;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence.DataAccess;

internal sealed class WorkflowQueryData(InventoryDbContext db) : IWorkflowQueryData
{
    public async Task<IReadOnlyList<PendingStep>> PendingStepsAsync(Guid? requestId, CancellationToken cancellationToken)
    {
        var requests = await db.ApprovalRequests.AsNoTracking()
            .Where(r => r.StatusCode == ApprovalRequestStatuses.Pending && (requestId == null || r.Id == requestId))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        if (requests.Count == 0)
        {
            return [];
        }

        var ids = requests.Select(r => r.Id).ToList();
        var steps = (await db.ApprovalRequestSteps.AsNoTracking().Where(s => ids.Contains(s.RequestId)).ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToLookup(s => s.RequestId);
        var roles = await db.Roles.AsNoTracking().Select(r => new { r.Id, r.RoleCode, r.Name, r.PortalCode }).ToDictionaryAsync(r => r.Id, cancellationToken).ConfigureAwait(false);

        var result = new List<PendingStep>();
        foreach (var request in requests)
        {
            var all = steps[request.Id].OrderBy(s => s.StepNo).ToList();
            var current = all.FirstOrDefault(s => s.DecisionCode is null);
            if (current is null)
            {
                continue;
            }

            var role = current.RequiredRoleId is { } roleId && roles.TryGetValue(roleId, out var r) ? r : null;
            result.Add(new PendingStep(
                request.Id, request.ActionCode, request.SubjectType, request.SubjectId, request.SubjectReference, request.ScopeUnitId, request.MakerUserId, request.SubmittedAt,
                current.StepNo, all.Count, current.StepActionCode, current.RequiredRoleId, role?.RoleCode, role?.Name, role?.PortalCode, current.RequiredAppointmentId,
                current.AllowPriorStepApprover, [.. all.Where(s => s.DecidedByUserId is not null).Select(s => s.DecidedByUserId!.Value)]));
        }

        return result;
    }

    public async Task<IReadOnlyList<RequestStepRow>> RequestStepsAsync(Guid requestId, CancellationToken cancellationToken) =>
        await db.ApprovalRequestSteps.AsNoTracking().Where(s => s.RequestId == requestId).OrderBy(s => s.StepNo)
            .Select(s => new RequestStepRow(
                s.StepNo, s.StepActionCode,
                db.Roles.Where(r => r.Id == s.RequiredRoleId).Select(r => r.Name).FirstOrDefault(),
                db.Roles.Where(r => r.Id == s.RequiredRoleId).Select(r => r.PortalCode).FirstOrDefault(),
                s.DecisionCode,
                db.Users.Where(u => u.Id == s.DecidedByUserId).Select(u => u.DisplayName).FirstOrDefault(),
                s.DecidedAt))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<(Guid? UnitId, string Name)?> PersonAsync(Guid personId, CancellationToken cancellationToken)
    {
        var found = await db.Persons.AsNoTracking().Where(p => p.Id == personId)
            .Select(p => new
            {
                p.PersonnelNumber, p.FullName,
                UnitId = db.Postings.Where(x => x.PersonId == p.Id && x.ToDate == null && x.PostingTypeCode == "POSTED").Select(x => (Guid?)x.UnitId).FirstOrDefault(),
            })
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return found is null ? null : (found.UnitId, $"{found.PersonnelNumber} - {found.FullName}");
    }

    public async Task<IReadOnlyDictionary<Guid, (string Name, string? PortalCode)>> RoleNamesAsync(CancellationToken cancellationToken) =>
        (await db.Roles.AsNoTracking().Select(r => new { r.Id, r.Name, r.PortalCode }).ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToDictionary(r => r.Id, r => (r.Name, r.PortalCode));

    public async Task<IReadOnlyList<Guid>> SubtreeAsync(Guid unitId, CancellationToken cancellationToken)
    {
        var children = (await db.Units.AsNoTracking().Where(u => u.ParentUnitId != null).Select(u => new { u.Id, u.ParentUnitId }).ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToLookup(u => u.ParentUnitId!.Value, u => u.Id);
        var result = new List<Guid> { unitId };
        for (var i = 0; i < result.Count && i < 100_000; i++)
        {
            result.AddRange(children[result[i]]);
        }

        return result;
    }

    public async Task<IReadOnlyList<UserGrant>> UserGrantsAsync(Guid userId, DateOnly today, CancellationToken cancellationToken) =>
        await (from g in db.UserRoles.AsNoTracking()
               join r in db.Roles.AsNoTracking() on g.RoleId equals r.Id
               where g.UserId == userId && r.IsActive && g.ValidFrom <= today && (g.ValidTo == null || g.ValidTo >= today)
               select new UserGrant(g.Id, r.Id, r.RoleCode, g.ScopeUnitId, g.IncludeSubunits, r.PortalCode))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Guid>> UserAppointmentIdsAsync(Guid userId, DateOnly today, CancellationToken cancellationToken) =>
        await (from u in db.Users.AsNoTracking()
               join h in db.AppointmentHoldings.AsNoTracking() on u.PersonId equals h.PersonId
               where u.Id == userId && h.FromDate <= today && (h.ToDate == null || h.ToDate >= today)
               select h.AppointmentId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<(Guid RequestId, string StatusCode, int? LastStepNo, string? LastStepAction, string? LastDecision)?> LatestRequestAsync(
        string subjectType, Guid subjectId, CancellationToken cancellationToken)
    {
        var request = await db.ApprovalRequests.AsNoTracking().Where(r => r.SubjectType == subjectType && r.SubjectId == subjectId)
            .OrderByDescending(r => r.SubmittedAt).ThenByDescending(r => r.Id).Select(r => new { r.Id, r.StatusCode }).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (request is null)
        {
            return null;
        }

        var last = await db.ApprovalRequestSteps.AsNoTracking().Where(s => s.RequestId == request.Id && s.DecisionCode != null)
            .OrderByDescending(s => s.StepNo).Select(s => new { s.StepNo, s.StepActionCode, s.DecisionCode }).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return (request.Id, request.StatusCode, last?.StepNo, last?.StepActionCode, last?.DecisionCode);
    }

    public async Task<IReadOnlySet<Guid>> UrgentIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return new HashSet<Guid>();
        }

        var open = await db.PermanentIssues.AsNoTracking()
            .Where(p => p.IsUrgent && (ids.Contains(p.DemandId) || ids.Contains(p.Id)) && p.StageCode != Inventory.Domain.Modules.Demands.PermanentIssueStages.Closed
                && p.StageCode != Inventory.Domain.Modules.Demands.PermanentIssueStages.Cancelled && p.StageCode != Inventory.Domain.Modules.Demands.PermanentIssueStages.Expired)
            .Select(p => new { p.Id, p.DemandId }).ToListAsync(cancellationToken).ConfigureAwait(false);
        return open.SelectMany(p => new[] { p.Id, p.DemandId }).ToHashSet();
    }

    public async Task<IReadOnlyList<DemandListItem>> MakerOpenDemandsAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.Demands.AsNoTracking()
            .Where(d => d.MakerUserId == userId && (d.StatusCode == DemandStatuses.Draft || d.StatusCode == DemandStatuses.Returned))
            .OrderBy(d => d.CreatedAt)
            .Select(d => new DemandListItem(d.Id, d.DemandNumber, d.UnitId, d.StatusCode, d.Purpose, d.RequiredBy, d.CreatedAt, d.MakerUserId, null, d.SubmittedAt,
                d.ApprovalRequestId, db.DemandLines.Count(l => l.DemandId == d.Id)))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<OpenTransfer>> OpenTransfersAsync(CancellationToken cancellationToken)
    {
        string[] moving = [TransferRequestStatuses.Raised, TransferRequestStatuses.Approved, TransferRequestStatuses.Prepared, TransferRequestStatuses.Verified, TransferRequestStatuses.InTransit, TransferRequestStatuses.Transferred];
        return await (from r in db.TransferRequests.AsNoTracking()
                      join s in db.Stores.AsNoTracking() on r.ToStoreId equals s.Id
                      where moving.Contains(r.StatusCode) || (r.IsTemporary && r.BroughtBackAt == null && r.StatusCode == TransferRequestStatuses.Closed)
                      orderby r.RequestedAt
                      select new OpenTransfer(r.Id, r.TransferNumber, r.UnitId, s.UnitId, r.StatusCode, r.IsTemporary, r.ExpectedReturnOn, r.RequestedAt, r.CarrierSignedAt))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<OpenReturn>> OpenReturnsAsync(CancellationToken cancellationToken)
    {
        string[] open = [ReturnRequestStatuses.Requested, ReturnRequestStatuses.Presented, ReturnRequestStatuses.Received, ReturnRequestStatuses.Verified, ReturnRequestStatuses.Acknowledged];
        return await db.ReturnRequests.AsNoTracking()
            .Where(r => open.Contains(r.StatusCode))
            .OrderBy(r => r.RequestedAt)
            .Select(r => new OpenReturn(r.Id, r.ReturnNumber, r.UnitId, r.StatusCode, r.RequestedAt,
                r.StatusCode == ReturnRequestStatuses.Received
                && db.ReturnLines.Any(l => l.RequestId == r.Id && l.LineStatusCode == ReturnLineStatuses.Received && l.ConditionValueId == null)))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<UnreportedDamage>> UnreportedDamageAsync(CancellationToken cancellationToken) =>
        await (from l in db.ReturnLines.AsNoTracking()
               join r in db.ReturnRequests.AsNoTracking() on l.RequestId equals r.Id
               join il in db.DocumentLines.AsNoTracking() on l.IssueLineId equals il.Id
               join c in db.LookupValues.AsNoTracking() on l.ConditionValueId equals c.Id
               join s in db.SerializedItems.AsNoTracking() on il.SerializedItemId equals s.Id
               where c.ValueCode == "DEFECT_REPORTED" && (l.LineStatusCode == ReturnLineStatuses.Received || l.LineStatusCode == ReturnLineStatuses.Posted)
                     && l.ReturnDocumentLineId != null && r.StatusCode != ReturnRequestStatuses.Cancelled
                     && !db.Defects.Any(d => d.SerializedItemId == s.Id && d.DetectedAt >= r.RequestedAt)
               orderby r.RequestedAt
               select new UnreportedDamage(r.Id, r.ReturnNumber, r.UnitId, s.SerialNumber, r.RequestedAt))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<InTransitDispatch>> InTransitDispatchesAsync(Guid? dispatchDocumentId, CancellationToken cancellationToken) =>
        await (from d in db.Documents.AsNoTracking()
               join s in db.Stores.AsNoTracking() on d.ToStoreId equals s.Id
               where d.DocumentKindCode == DocumentKinds.Transfer && d.PresenceCode == Domain.Modules.Inventory.HoldingPresences.InTransit
                     && d.StatusCode == DocumentStatuses.Posted
                     && (dispatchDocumentId == null || d.Id == dispatchDocumentId)
                     && !db.Documents.Any(r => r.DispatchDocumentId == d.Id && r.StatusCode != DocumentStatuses.Cancelled)
                     && !db.TransferRequests.Any(t => t.DispatchDocumentId == d.Id)   // a W6 dispatch is received on the transfer desk
                     && !db.Documents.Any(r => r.ReversesDocumentId == d.Id && r.StatusCode == DocumentStatuses.Posted)
               orderby d.EffectiveAt
               select new InTransitDispatch(d.Id, d.DocumentNumber, d.FromStoreId!.Value, d.ToStoreId!.Value, s.UnitId, d.EffectiveAt))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<(Guid DocumentId, string DocumentNumber, Guid UnitId)>> RecentDispatchReceiptsAsync(int take, CancellationToken cancellationToken) =>
        (await db.Documents.AsNoTracking()
            .Where(d => d.DispatchDocumentId != null && d.StatusCode == DocumentStatuses.Posted)
            .OrderByDescending(d => d.PostedAt).Take(take)
            .Select(d => new { d.Id, d.DocumentNumber, d.UnitId }).ToListAsync(cancellationToken).ConfigureAwait(false))
        .Select(d => (d.Id, d.DocumentNumber, d.UnitId)).ToList();
}
