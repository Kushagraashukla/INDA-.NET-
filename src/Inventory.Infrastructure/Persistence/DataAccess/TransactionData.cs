using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Transactions;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence.DataAccess;

internal sealed class TransactionData(InventoryDbContext db) : ITransactionData
{
    public Task<TransactionDocument?> FindDocumentAsync(Guid id, CancellationToken cancellationToken) =>
        db.Documents.FirstOrDefaultAsync(d => d.Id == id, cancellationToken);

    public Task<DocumentAcknowledgement?> FindAcknowledgementAsync(Guid documentId, CancellationToken cancellationToken) =>
        db.DocumentAcknowledgements.AsNoTracking().FirstOrDefaultAsync(a => a.DocumentId == documentId, cancellationToken);

    public Task<DocumentClosure?> FindClosureAsync(Guid documentId, CancellationToken cancellationToken) =>
        db.DocumentClosures.FirstOrDefaultAsync(c => c.DocumentId == documentId, cancellationToken);

    public Task<bool> IsUnderReviewAsync(Guid documentId, CancellationToken cancellationToken) =>
        (from d in db.Discrepancies.AsNoTracking()
         join l in db.DocumentLines.AsNoTracking() on d.SourceDocumentLineId equals l.Id
         where l.DocumentId == documentId
               && d.StatusCode != Domain.Modules.Reconciliation.DiscrepancyStatuses.Resolved && d.StatusCode != Domain.Modules.Reconciliation.DiscrepancyStatuses.Cancelled
         select d.Id).AnyAsync(cancellationToken);

    public async Task<bool> HasWriteOffBasisAsync(Guid itemTypeId, Guid? serializedItemId, Guid unitId, CancellationToken cancellationToken)
    {
        if (serializedItemId is { } serial)
        {
            return await db.Condemnations.AsNoTracking().AnyAsync(c => c.SerializedItemId == serial && c.StatusCode == Domain.Modules.Maintenance.CondemnationStatuses.Approved, cancellationToken).ConfigureAwait(false)
                || await db.LossReports.AsNoTracking().AnyAsync(l => l.SerializedItemId == serial && l.StatusCode == Domain.Modules.Reconciliation.LossStatuses.Closed, cancellationToken).ConfigureAwait(false);
        }

        return await db.LossReports.AsNoTracking().AnyAsync(l => l.ItemTypeId == itemTypeId && l.UnitId == unitId && l.StatusCode == Domain.Modules.Reconciliation.LossStatuses.Closed, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<DocumentLine>> GetLinesAsync(Guid documentId, CancellationToken cancellationToken) =>
        await db.DocumentLines.Where(l => l.DocumentId == documentId).OrderBy(l => l.LineNo).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<DocumentLine?> FindLineAsync(Guid id, CancellationToken cancellationToken) =>
        db.DocumentLines.FirstOrDefaultAsync(l => l.Id == id, cancellationToken);

    public async Task<IReadOnlyList<IdentifierCorrection>> GetIdentifierCorrectionsAsync(Guid documentId, CancellationToken cancellationToken) =>
        await db.IdentifierCorrections.Where(c => c.DocumentId == documentId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<int> GetAccountedQuantityAsync(Guid relatedLineId, string kind, CancellationToken cancellationToken) =>
        await (
            from l in db.DocumentLines
            join d in db.Documents on l.DocumentId equals d.Id
            where l.RelatedLineId == relatedLineId && d.DocumentKindCode == kind && d.StatusCode == DocumentStatuses.Posted
                  && !db.Documents.Any(r => r.ReversesDocumentId == d.Id && r.StatusCode == DocumentStatuses.Posted)
            select (int?)l.Quantity).SumAsync(cancellationToken).ConfigureAwait(false) ?? 0;

    public Task<bool> IsReversedAsync(Guid documentId, CancellationToken cancellationToken) =>
        db.Documents.AnyAsync(r => r.ReversesDocumentId == documentId && r.StatusCode == DocumentStatuses.Posted, cancellationToken);

    public Task<bool> HasLiveDispatchReceiptAsync(Guid dispatchDocumentId, CancellationToken cancellationToken) =>
        db.Documents.AnyAsync(r => r.DispatchDocumentId == dispatchDocumentId && r.StatusCode != DocumentStatuses.Cancelled, cancellationToken);

    public Task<DocumentSeries?> FindSeriesAsync(Guid unitId, string kind, int year, CancellationToken cancellationToken) =>
        db.DocumentSeries.FirstOrDefaultAsync(s => s.UnitId == unitId && s.DocumentKindCode == kind && s.CalendarYear == year, cancellationToken);

    public async Task<IReadOnlyList<AccountingPeriod>> GetPeriodsAsync(Guid unitId, CancellationToken cancellationToken) =>
        await db.AccountingPeriods.AsNoTracking().Where(p => p.UnitId == unitId).OrderBy(p => p.StartDate).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<AccountingPeriod?> FindPeriodAsync(Guid id, CancellationToken cancellationToken) =>
        db.AccountingPeriods.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Holding>> FindHoldingsAsync(HoldingQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var holdings = db.Holdings.Where(h => h.ItemTypeId == query.ItemTypeId && h.SerializedItemId == query.SerializedItemId && h.LotId == query.LotId);
        if (query.StoreId is { } storeId)
        {
            holdings = holdings.Where(h => h.StoreId == storeId);
        }

        if (query.OwnerUnitId is { } ownerId)
        {
            holdings = holdings.Where(h => h.OwnerUnitId == ownerId);
        }

        if (query.ExcludeOwnerUnitId is { } excludedOwner)
        {
            holdings = holdings.Where(h => h.OwnerUnitId != excludedOwner);
        }

        if (query.PresenceCode is { } presence)
        {
            holdings = holdings.Where(h => h.PresenceCode == presence);
        }

        holdings = query.Assignee switch
        {
            AssigneeMatch.Unassigned => holdings.Where(h => h.AssignedPersonId == null && h.AssignedTeamId == null),
            AssigneeMatch.Exact => holdings.Where(h => h.AssignedPersonId == query.AssignedPersonId && h.AssignedTeamId == query.AssignedTeamId),
            _ => holdings,
        };

        // Stable allocation order: in-store stock first, then the oldest row (GUID v7 ids are time-ordered).
        return await holdings.OrderBy(h => h.PresenceCode == HoldingPresences.InStore ? 0 : 1).ThenBy(h => h.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<Holding?> FindHoldingAsync(StockFacets facets, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(facets);
        return db.Holdings.FirstOrDefaultAsync(
            h => h.ItemTypeId == facets.ItemTypeId && h.SerializedItemId == facets.SerializedItemId && h.LotId == facets.LotId
                 && h.OwnerUnitId == facets.OwnerUnitId && h.StoreId == facets.StoreId && h.PresenceCode == facets.PresenceCode
                 && h.CustodianAppointmentId == facets.CustodianAppointmentId && h.CustodianPersonId == facets.CustodianPersonId
                 && h.AssignedPersonId == facets.AssignedPersonId && h.AssignedTeamId == facets.AssignedTeamId,
            cancellationToken);
    }

    public async Task<IReadOnlyList<LedgerEntry>> GetLedgerEntriesAsync(Guid documentId, CancellationToken cancellationToken) =>
        await db.LedgerEntries.AsNoTracking().Where(e => e.DocumentId == documentId).OrderBy(e => e.EntrySeq).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<LedgerEntry>> GetSerializedItemLedgerAsync(Guid serializedItemId, CancellationToken cancellationToken) =>
        await db.LedgerEntries.AsNoTracking().Where(e => e.SerializedItemId == serializedItemId).OrderBy(e => e.EntrySeq)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<LedgerPosition>> GetLedgerPositionsAsync(CancellationToken cancellationToken)
    {
        var rows = await db.LedgerEntries.AsNoTracking()
            .GroupBy(e => new
            {
                e.ItemTypeId, e.SerializedItemId, e.LotId, e.OwnerUnitId, e.StoreId, e.PresenceCode,
                e.CustodianAppointmentId, e.CustodianPersonId, e.AssignedPersonId, e.AssignedTeamId,
            })
            .Select(g => new { g.Key, Quantity = g.Sum(e => e.QuantityDelta), Last = g.Max(e => e.EntrySeq) })
            .Where(g => g.Quantity != 0)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. rows.Select(r => new LedgerPosition(
            new StockFacets(r.Key.ItemTypeId, r.Key.SerializedItemId, r.Key.LotId, r.Key.OwnerUnitId, r.Key.StoreId, r.Key.PresenceCode,
                r.Key.CustodianAppointmentId, r.Key.CustodianPersonId, r.Key.AssignedPersonId, r.Key.AssignedTeamId),
            r.Quantity,
            r.Last))];
    }

    public async Task<IReadOnlyList<Holding>> GetAllHoldingsAsync(CancellationToken cancellationToken) =>
        await db.Holdings.ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<(int Quantity, long Watermark)> GetBookQuantityAsync(
        Guid itemTypeId, Guid? serializedItemId, Guid? lotId, Guid? storeId, CancellationToken cancellationToken)
    {
        var watermark = await db.LedgerEntries.MaxAsync(e => (long?)e.EntrySeq, cancellationToken).ConfigureAwait(false) ?? 0;
        var entries = db.LedgerEntries.Where(e => e.EntrySeq <= watermark && e.ItemTypeId == itemTypeId
                                                  && e.SerializedItemId == serializedItemId && e.LotId == lotId);
        if (storeId is { } store)
        {
            entries = entries.Where(e => e.StoreId == store);
        }

        var quantity = await entries.SumAsync(e => (int?)e.QuantityDelta, cancellationToken).ConfigureAwait(false) ?? 0;
        return (quantity, watermark);
    }

    public void Add(object entity) => db.Add(entity);

    public void Remove(object entity) => db.Remove(entity);
}
