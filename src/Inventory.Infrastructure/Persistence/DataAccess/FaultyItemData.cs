using Inventory.Application.Modules.Maintenance;
using Inventory.Domain.Modules.Demands;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Maintenance;
using Inventory.Domain.Modules.Transactions;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence.DataAccess;

/// <summary>Persistence of the W4 faulty-item desk, over the existing <c>mnt_repair_*</c> tables. Also answers the W6 clearance question.</summary>
internal sealed class FaultyItemData(InventoryDbContext db) : IFaultyItemData, IRepairOutwardClearance
{
    private static readonly string[] ClearedStages = [FaultyStages.DemandApproved, FaultyStages.AtWorkshop];

    public void Add(object entity) => db.Add(entity);

    public async Task<bool> IsClearedAsync(Guid serializedItemId, CancellationToken cancellationToken) =>
        await db.RepairFlows.AsNoTracking()
            .AnyAsync(f => f.SerializedItemId == serializedItemId && f.ClosedAt == null && ClearedStages.Contains(f.StageCode), cancellationToken).ConfigureAwait(false);

    public async Task<bool> IsAcceptedSinceAsync(Guid serializedItemId, DateTime since, CancellationToken cancellationToken) =>
        await (from a in db.RepairAcceptances.AsNoTracking() join f in db.RepairFlows.AsNoTracking() on a.FlowId equals f.Id
               where f.SerializedItemId == serializedItemId && a.ResultCode == "ACCEPTED" && a.AcceptedAt >= since select a.Id).AnyAsync(cancellationToken).ConfigureAwait(false);

    public Task<RepairFlow?> FindFlowTrackedAsync(Guid flowId, CancellationToken cancellationToken) =>
        db.RepairFlows.FirstOrDefaultAsync(f => f.Id == flowId, cancellationToken);

    public Task<RepairFlow?> FindOpenFlowForItemAsync(Guid serializedItemId, CancellationToken cancellationToken) =>
        db.RepairFlows.AsNoTracking().FirstOrDefaultAsync(f => f.SerializedItemId == serializedItemId && f.ClosedAt == null, cancellationToken);

    public async Task<IReadOnlyList<Defect>> GetOpenDefectsAsync(Guid serializedItemId, CancellationToken cancellationToken) =>
        await db.Defects.AsNoTracking().Where(d => d.SerializedItemId == serializedItemId && d.StatusCode == DefectStatuses.Open).OrderBy(d => d.DetectedAt).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Defect>> GetFlowDefectsAsync(Guid flowId, CancellationToken cancellationToken) =>
        await (from l in db.RepairFlowDefects.AsNoTracking() join d in db.Defects.AsNoTracking() on l.DefectId equals d.Id where l.FlowId == flowId select d).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<MaintenanceCase?> FindCaseTrackedAsync(Guid caseId, CancellationToken cancellationToken) =>
        db.MaintenanceCases.FirstOrDefaultAsync(c => c.Id == caseId, cancellationToken);

    public Task<Defect?> FindDefectTrackedAsync(Guid defectId, CancellationToken cancellationToken) =>
        db.Defects.FirstOrDefaultAsync(d => d.Id == defectId, cancellationToken);

    public async Task<IReadOnlyList<RepairAssessment>> GetAssessmentsAsync(Guid flowId, CancellationToken cancellationToken) =>
        await db.RepairAssessments.AsNoTracking().Where(a => a.FlowId == flowId).OrderBy(a => a.AssessmentNo).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<RepairReview?> FindReviewTrackedAsync(Guid assessmentId, CancellationToken cancellationToken) =>
        db.RepairReviews.FirstOrDefaultAsync(r => r.AssessmentId == assessmentId, cancellationToken);

    public Task<RepairDemand?> FindLiveDemandTrackedAsync(Guid flowId, CancellationToken cancellationToken) =>
        db.RepairDemands.FirstOrDefaultAsync(d => d.FlowId == flowId && d.CancelledAt == null, cancellationToken);

    public Task<RepairDemand?> FindLatestDemandAsync(Guid flowId, CancellationToken cancellationToken) =>
        db.RepairDemands.AsNoTracking().Where(d => d.FlowId == flowId).OrderByDescending(d => d.RaisedAt).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<RepairStageHistory>> GetHistoryAsync(Guid flowId, CancellationToken cancellationToken) =>
        await db.RepairStageHistories.AsNoTracking().Where(h => h.FlowId == flowId).OrderBy(h => h.Seq).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<RepairDispatch>> GetLegsTrackedAsync(Guid flowId, CancellationToken cancellationToken) =>
        await db.RepairDispatches.Where(l => l.FlowId == flowId).OrderBy(l => l.RoundNo).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<TransactionDocument?> FindPostedDispatchOfSerialAsync(Guid serializedItemId, DateTime since, Guid? fromStoreId, CancellationToken cancellationToken)
    {
        var linked = db.RepairDispatches.AsNoTracking().Where(l => l.DispatchDocumentId != null).Select(l => l.DispatchDocumentId);
        return await (from r in db.TransferRequests.AsNoTracking()
                      join l in db.TransferLines.AsNoTracking() on r.Id equals l.RequestId
                      join d in db.Documents.AsNoTracking() on r.DispatchDocumentId equals d.Id
                      where l.SerializedItemId == serializedItemId && d.PostedAt != null && d.PostedAt >= since && !linked.Contains(d.Id) && (fromStoreId == null || r.FromStoreId == fromStoreId)
                      orderby d.PostedAt descending
                      select d).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<Guid?> FindToStoreOfDocumentAsync(Guid documentId, CancellationToken cancellationToken) =>
        await db.TransferRequests.AsNoTracking().Where(r => r.DispatchDocumentId == documentId).Select(r => (Guid?)r.ToStoreId).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    public async Task<Guid?> FindReceiptOfDispatchAsync(Guid dispatchDocumentId, CancellationToken cancellationToken) =>
        await db.TransferRequests.AsNoTracking().Where(r => r.DispatchDocumentId == dispatchDocumentId).Select(r => r.ReceiptDocumentId).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    public async Task<Guid?> FindStoreInStoreAsync(Guid serializedItemId, CancellationToken cancellationToken) =>
        await db.Holdings.AsNoTracking().Where(h => h.SerializedItemId == serializedItemId && h.Quantity > 0 && h.PresenceCode == HoldingPresences.InStore && h.AssignedPersonId == null && h.AssignedTeamId == null)
            .Select(h => (Guid?)h.StoreId).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    public async Task<bool> IsIssuedAsync(Guid serializedItemId, CancellationToken cancellationToken) =>
        await db.Holdings.AsNoTracking().AnyAsync(
            h => h.SerializedItemId == serializedItemId && h.Quantity > 0 && (h.AssignedPersonId != null || h.AssignedTeamId != null || h.PresenceCode == HoldingPresences.OutOnDuty), cancellationToken).ConfigureAwait(false);

    public async Task<Guid> FindUnitOfItemAsync(Guid serializedItemId, CancellationToken cancellationToken)
    {
        var unit = await db.Holdings.AsNoTracking().Where(h => h.SerializedItemId == serializedItemId).OrderByDescending(h => h.Quantity).Select(h => h.OwnerUnitId).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return unit != Guid.Empty ? unit : throw new Inventory.Application.Common.Errors.NotFoundException("Serialized item", serializedItemId);
    }

    public async Task<string?> FindUserNameAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.DisplayName).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<FaultReported>> ListFaultReportedAsync(IReadOnlyCollection<Guid> unitIds, CancellationToken cancellationToken)
    {
        var scope = await UnitScopeAsync(unitIds, cancellationToken).ConfigureAwait(false);
        var rows = await (from d in db.Defects.AsNoTracking()
                          join s in db.SerializedItems.AsNoTracking() on d.SerializedItemId equals s.Id
                          join t in db.ItemTypes.AsNoTracking() on s.ItemTypeId equals t.Id
                          where d.StatusCode == DefectStatuses.Open
                                && !db.RepairFlows.Any(f => f.SerializedItemId == s.Id && f.ClosedAt == null)
                                && db.Holdings.Any(h => h.SerializedItemId == s.Id && h.Quantity > 0 && scope.Contains(h.OwnerUnitId))
                          select new { d.SerializedItemId, t.Nomenclature, s.SerialNumber, d.DefectNumber, d.Description, d.DetectedAt, Unit = db.Holdings.Where(h => h.SerializedItemId == s.Id && h.Quantity > 0).Select(h => h.OwnerUnitId).FirstOrDefault() }).ToListAsync(cancellationToken).ConfigureAwait(false);
        var issued = await db.Holdings.AsNoTracking()
            .Where(h => h.SerializedItemId != null && h.Quantity > 0 && (h.AssignedPersonId != null || h.AssignedTeamId != null || h.PresenceCode == HoldingPresences.OutOnDuty))
            .Select(h => h.SerializedItemId!.Value).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.GroupBy(r => r.SerializedItemId).Select(g => new FaultReported(
            g.Key, g.First().Nomenclature, g.First().SerialNumber, g.Select(x => x.DefectNumber).ToList(), string.Join("; ", g.Select(x => x.Description)), g.Min(x => x.DetectedAt), issued.Contains(g.Key), g.First().Unit))
            .OrderBy(r => r.ReportedAt).ToList();
    }

    public async Task<IReadOnlyList<FaultyFlowSummary>> ListOpenFlowsAsync(IReadOnlyCollection<Guid> unitIds, CancellationToken cancellationToken)
    {
        var scope = await UnitScopeAsync(unitIds, cancellationToken).ConfigureAwait(false);
        var rows = await (from f in db.RepairFlows.AsNoTracking()
                          join s in db.SerializedItems.AsNoTracking() on f.SerializedItemId equals s.Id
                          join t in db.ItemTypes.AsNoTracking() on s.ItemTypeId equals t.Id
                          where f.ClosedAt == null && db.Holdings.Any(h => h.SerializedItemId == s.Id && h.Quantity > 0 && scope.Contains(h.OwnerUnitId))
                          orderby f.OpenedAt
                          select new
                          {
                              f.Id, f.SerializedItemId, t.Nomenclature, s.SerialNumber, f.StageCode, f.OpenedAt,
                              Unit = db.Holdings.Where(h => h.SerializedItemId == s.Id).Select(h => h.OwnerUnitId).FirstOrDefault(),
                              Class = db.RepairAssessments.Where(a => a.FlowId == f.Id).OrderByDescending(a => a.AssessmentNo).Select(a => a.ClassificationCode).FirstOrDefault(),
                              Demand = db.RepairDemands.Where(d => d.FlowId == f.Id).OrderByDescending(d => d.RaisedAt).Select(d => d.DemandNumber).FirstOrDefault(),
                              Jco = db.RepairStageHistories.Any(h => h.FlowId == f.Id && h.Note == "Records confirmed (JCO)"),
                              Qm = db.RepairStageHistories.Any(h => h.FlowId == f.Id && h.Note == "Records confirmed (QM)"),
                          }).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(r => new FaultyFlowSummary(r.Id, r.SerializedItemId, r.Nomenclature, r.SerialNumber, r.StageCode, r.Class, r.Demand, r.OpenedAt, r.Unit, 0, false, false, r.Jco, r.Qm)).ToList();
    }

    public async Task<FaultyFlowView?> GetViewAsync(Guid flowId, CancellationToken cancellationToken)
    {
        var f = await db.RepairFlows.AsNoTracking().FirstOrDefaultAsync(x => x.Id == flowId, cancellationToken).ConfigureAwait(false);
        if (f is null)
        {
            return null;
        }

        var item = await (from s in db.SerializedItems.AsNoTracking() join t in db.ItemTypes.AsNoTracking() on s.ItemTypeId equals t.Id where s.Id == f.SerializedItemId select new { t.Nomenclature, s.SerialNumber })
            .FirstAsync(cancellationToken).ConfigureAwait(false);
        var caseNumber = f.CaseId is { } cid ? await db.MaintenanceCases.AsNoTracking().Where(c => c.Id == cid).Select(c => c.CaseNumber).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false) : null;
        var defects = await GetFlowDefectsAsync(flowId, cancellationToken).ConfigureAwait(false);
        var assessment = (await GetAssessmentsAsync(flowId, cancellationToken).ConfigureAwait(false)).LastOrDefault();
        var review = assessment is null ? null : await db.RepairReviews.AsNoTracking().FirstOrDefaultAsync(r => r.AssessmentId == assessment.Id, cancellationToken).ConfigureAwait(false);
        var demand = await FindLatestDemandAsync(flowId, cancellationToken).ConfigureAwait(false);
        var legs = await db.RepairDispatches.AsNoTracking().Where(l => l.FlowId == flowId && l.LegCode == "OUTWARD").OrderBy(l => l.RoundNo).ToListAsync(cancellationToken).ConfigureAwait(false);
        string? dispatchNumber = null;
        if (legs.LastOrDefault()?.DispatchDocumentId is { } did)
        {
            dispatchNumber = await db.Documents.AsNoTracking().Where(d => d.Id == did).Select(d => d.DocumentNumber).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        }

        var history = await GetHistoryAsync(flowId, cancellationToken).ConfigureAwait(false);
        var names = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken).ConfigureAwait(false);
        var unit = await FindUnitOfItemAsync(f.SerializedItemId, cancellationToken).ConfigureAwait(false);
        return new FaultyFlowView(
            f.Id, f.SerializedItemId, item.Nomenclature, item.SerialNumber, f.StageCode, unit, caseNumber, f.OpenedAt, defects.Select(d => d.DefectNumber).ToList(),
            assessment?.ClassificationCode, assessment?.Findings, review?.ReviewedAt, review?.QmInformedAt, demand?.Id, demand?.DemandNumber, demand?.StatusCode, demand?.AuthorityReference,
            demand?.RaisedByUserId, legs.Count, dispatchNumber, f.ClosedAt is not null, f.CloseOutcomeCode,
            history.Any(h => h.Note == "Records confirmed (JCO)"), history.Any(h => h.Note == "Records confirmed (QM)"),
            history.Select(h => new FaultyHistoryRow(h.Seq, h.FromStage, h.ToStage, h.ChangedAt, names.GetValueOrDefault(h.ChangedByUserId), h.Note)).ToList(),
            defects.Select(d => d.Description).ToList(), assessment is null ? null : names.GetValueOrDefault(assessment.AssessedByUserId), assessment?.AssessedAt);
    }

    private async Task<List<Guid>> UnitScopeAsync(IReadOnlyCollection<Guid> roots, CancellationToken cancellationToken)
    {
        var all = await db.Units.AsNoTracking().Select(u => new { u.Id, u.ParentUnitId }).ToListAsync(cancellationToken).ConfigureAwait(false);
        var units = roots.ToList();
        for (var i = 0; i < units.Count; i++)
        {
            units.AddRange(all.Where(u => u.ParentUnitId == units[i]).Select(u => u.Id));
        }

        return units;
    }
}
