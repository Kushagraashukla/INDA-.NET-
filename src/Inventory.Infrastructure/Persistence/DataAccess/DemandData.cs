using Inventory.Application.Modules.Demands;
using Inventory.Application.Modules.Maintenance;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Demands;
using Inventory.Domain.Modules.Maintenance;
using Inventory.Domain.Modules.Transactions;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence.DataAccess;

internal sealed class DemandData(InventoryDbContext db) : IDemandData
{
    public Task<Demand?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.Demands.FirstOrDefaultAsync(d => d.Id == id, cancellationToken);

    public Task<bool> HasExternalStageAsync(Guid demandId, CancellationToken cancellationToken) =>
        db.DemandExternalStages.AnyAsync(x => x.DemandId == demandId, cancellationToken);

    public Task<bool> IsPermanentIssueAsync(Guid demandId, CancellationToken cancellationToken) =>
        db.PermanentIssues.AnyAsync(x => x.DemandId == demandId, cancellationToken);

    public async Task<IReadOnlyList<DemandLine>> GetLinesTrackedAsync(Guid demandId, CancellationToken cancellationToken) =>
        await db.DemandLines.Where(l => l.DemandId == demandId).OrderBy(l => l.LineNo).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Demand>> FindByDispatchAsync(Guid dispatchDocumentId, CancellationToken cancellationToken) =>
        await (from e in db.DemandEvents
               join d in db.Demands on e.DemandId equals d.Id
               where e.EventCode == DemandEvents.Dispatched && e.DocumentId == dispatchDocumentId
               select d).Distinct().ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Guid>> GetDispatchIdsAsync(Guid demandId, CancellationToken cancellationToken) =>
        await db.DemandEvents.AsNoTracking().Where(e => e.DemandId == demandId && e.EventCode == DemandEvents.Dispatched && e.DocumentId != null)
            .Select(e => e.DocumentId!.Value).Distinct().ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Guid>> GetReceivedDispatchIdsAsync(Guid demandId, CancellationToken cancellationToken) =>
        await (from e in db.DemandEvents.AsNoTracking()
               join r in db.Documents.AsNoTracking() on e.DocumentId equals r.Id
               where e.DemandId == demandId && e.EventCode == DemandEvents.Received && r.DispatchDocumentId != null
               select r.DispatchDocumentId!.Value).Distinct().ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<DemandListItem>> ListAsync(IReadOnlyCollection<Guid> unitIds, string? statusCode, int skip, int take, CancellationToken cancellationToken) =>
        await Filter(unitIds, statusCode).OrderByDescending(d => d.CreatedAt).Skip(skip).Take(take).Select(Project()).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<int> CountAsync(IReadOnlyCollection<Guid> unitIds, string? statusCode, CancellationToken cancellationToken) =>
        Filter(unitIds, statusCode).CountAsync(cancellationToken);

    public async Task<DemandDetail?> DetailAsync(Guid id, CancellationToken cancellationToken)
    {
        var demand = await db.Demands.AsNoTracking().Where(d => d.Id == id).Select(Project()).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (demand is null)
        {
            return null;
        }

        var remarks = await db.Demands.AsNoTracking().Where(d => d.Id == id).Select(d => d.Remarks).FirstAsync(cancellationToken).ConfigureAwait(false);
        var lines = await (from l in db.DemandLines.AsNoTracking()
                           join t in db.ItemTypes.AsNoTracking() on l.ItemTypeId equals t.Id
                           where l.DemandId == id
                           orderby l.LineNo
                           select new DemandLineView(l.Id, l.LineNo, l.ItemTypeId, t.ItemCode, t.Nomenclature, l.Quantity, l.Remarks))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var stages = await (from r in db.ApprovalRequests.AsNoTracking()
                            join s in db.ApprovalRequestSteps.AsNoTracking() on r.Id equals s.RequestId
                            where r.SubjectType == ApprovalSubjects.Demand && r.SubjectId == id
                            orderby r.SubmittedAt, r.Id, s.StepNo
                            select new DemandStageView(
                                r.Id, s.StepNo, s.StepActionCode,
                                db.Roles.Where(x => x.Id == s.RequiredRoleId).Select(x => x.RoleCode).FirstOrDefault(),
                                db.Roles.Where(x => x.Id == s.RequiredRoleId).Select(x => x.Name).FirstOrDefault(),
                                db.Roles.Where(x => x.Id == s.RequiredRoleId).Select(x => x.PortalCode).FirstOrDefault(),
                                s.DecisionCode,
                                db.Users.Where(u => u.Id == s.DecidedByUserId).Select(u => u.DisplayName).FirstOrDefault(),
                                s.DecidedAt, s.Remarks))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var events = await db.DemandEvents.AsNoTracking().Where(e => e.DemandId == id).OrderBy(e => e.OccurredAt).ThenBy(e => e.Id)
            .Select(e => new DemandEventView(
                e.EventCode, e.ActorUserId,
                db.Users.Where(u => u.Id == e.ActorUserId).Select(u => u.DisplayName).FirstOrDefault(),
                e.OccurredAt, e.ApprovalRequestId, e.DocumentId,
                db.Documents.Where(x => x.Id == e.DocumentId).Select(x => x.DocumentNumber).FirstOrDefault(),
                e.Remarks))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var external = await db.DemandExternalStages.AsNoTracking().Where(x => x.DemandId == id)
            .Select(x => new DemandExternalView(x.Reference, x.ForwardedAt, db.Users.Where(u => u.Id == x.ForwardedByUserId).Select(u => u.DisplayName).FirstOrDefault(), x.AuthorisedAt, x.IsSimulated))
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return new DemandDetail(demand, remarks, lines, stages, events, external);
    }

    public void Add(object entity) => db.Add(entity);

    public void Remove(object entity) => db.Remove(entity);

    private IQueryable<Demand> Filter(IReadOnlyCollection<Guid> unitIds, string? statusCode)
    {
        var query = db.Demands.AsNoTracking().Where(d => unitIds.Contains(d.UnitId));
        return statusCode is null ? query : query.Where(d => d.StatusCode == statusCode);
    }

    private System.Linq.Expressions.Expression<Func<Demand, DemandListItem>> Project() =>
        d => new DemandListItem(
            d.Id, d.DemandNumber, d.UnitId, d.StatusCode, d.Purpose, d.RequiredBy, d.CreatedAt, d.MakerUserId,
            db.Users.Where(u => u.Id == d.MakerUserId).Select(u => u.DisplayName).FirstOrDefault(),
            d.SubmittedAt, d.ApprovalRequestId, db.DemandLines.Count(l => l.DemandId == d.Id),
            db.PermanentIssues.Any(p => (p.DemandId == d.Id || p.Id == d.Id) && p.IsUrgent && p.StageCode != Inventory.Domain.Modules.Demands.PermanentIssueStages.Closed && p.StageCode != Inventory.Domain.Modules.Demands.PermanentIssueStages.Cancelled && p.StageCode != Inventory.Domain.Modules.Demands.PermanentIssueStages.Expired));
}

internal sealed class AcceptanceData(InventoryDbContext db) : IAcceptanceData
{
    public async Task<Guid?> FindInspectionTypeIdAsync(string typeCode, CancellationToken cancellationToken) =>
        await db.InspectionTypes.AsNoTracking().Where(t => t.TypeCode == typeCode && t.IsActive).Select(t => (Guid?)t.Id).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    public async Task<DateTime?> LastDispatchReceiptAtAsync(Guid? serializedItemId, Guid? lotId, CancellationToken cancellationToken)
    {
        var times = await (from l in db.DocumentLines.AsNoTracking()
                           join d in db.Documents.AsNoTracking() on l.DocumentId equals d.Id
                           where d.DocumentKindCode == DocumentKinds.Receipt && d.DispatchDocumentId != null && d.StatusCode == DocumentStatuses.Posted
                                 && (serializedItemId != null ? l.SerializedItemId == serializedItemId : l.LotId == lotId)
                                 && !db.Documents.Any(r => r.ReversesDocumentId == d.Id && r.StatusCode == DocumentStatuses.Posted)
                           select d.EffectiveAt).ToListAsync(cancellationToken).ConfigureAwait(false);
        return times.Count == 0 ? null : times.Max();
    }

    public Task<bool> HasDispatchReceiptIntoStoreAsync(Guid itemTypeId, Guid storeId, CancellationToken cancellationToken) =>
        (from l in db.DocumentLines.AsNoTracking()
         join d in db.Documents.AsNoTracking() on l.DocumentId equals d.Id
         where l.ItemTypeId == itemTypeId && l.SerializedItemId == null && l.LotId == null && d.ToStoreId == storeId
               && d.DocumentKindCode == DocumentKinds.Receipt && d.DispatchDocumentId != null && d.StatusCode == DocumentStatuses.Posted
               && !db.Documents.Any(r => r.ReversesDocumentId == d.Id && r.StatusCode == DocumentStatuses.Posted)
         select l.Id).AnyAsync(cancellationToken);

    public async Task<bool> IsAcceptedSinceAsync(Guid inspectionTypeId, Guid? serializedItemId, Guid? lotId, DateTime since, CancellationToken cancellationToken)
    {
        var times = await (from i in db.Inspections.AsNoTracking()
                           join ii in db.InspectionItems.AsNoTracking() on i.Id equals ii.InspectionId
                           where i.InspectionTypeId == inspectionTypeId && i.StatusCode == InspectionStatuses.Approved && ii.ResultCode == InspectionResults.Satisfactory
                                 && (serializedItemId != null ? ii.SerializedItemId == serializedItemId : ii.LotId == lotId)
                           select i.InspectedAt).ToListAsync(cancellationToken).ConfigureAwait(false);
        return times.Any(t => t >= since);
    }
}
