using Inventory.Application.Modules.Demands;
using Inventory.Domain.Modules.Demands;
using Inventory.Domain.Modules.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence.DataAccess;

/// <summary>Persistence and read models of the W6 transfer request. Reads are no-tracking; <c>Find…</c> return tracked entities.</summary>
internal sealed class TransferData(InventoryDbContext db) : ITransferData, Inventory.Application.Modules.Transactions.IDispatchReceiptGuard
{
    public async Task<bool> IsTransferDispatchAsync(Guid dispatchDocumentId, CancellationToken cancellationToken) =>
        await db.TransferRequests.AsNoTracking().AnyAsync(t => t.DispatchDocumentId == dispatchDocumentId, cancellationToken).ConfigureAwait(false);

    private static readonly string[] OpenStatuses =
    [
        TransferRequestStatuses.Raised, TransferRequestStatuses.Approved, TransferRequestStatuses.Prepared, TransferRequestStatuses.Verified, TransferRequestStatuses.InTransit,
    ];

    private static readonly string[] LiveDutyStatuses =
    [
        DutyIssueStatuses.Prepared, DutyIssueStatuses.Verified, DutyIssueStatuses.Issued, DutyIssueStatuses.HandedOver, DutyIssueStatuses.ReturnPrepared,
    ];

    public void Add(object entity) => db.Add(entity);

    public Task<TransferRequest?> FindRequestAsync(Guid id, CancellationToken cancellationToken) =>
        db.TransferRequests.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<IReadOnlyList<TransferLine>> FindLinesForUpdateAsync(Guid requestId, CancellationToken cancellationToken) =>
        await db.TransferLines.Where(x => x.RequestId == requestId).OrderBy(x => x.LineNo).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<TransferLine>> GetLinesAsync(Guid requestId, CancellationToken cancellationToken) =>
        await db.TransferLines.AsNoTracking().Where(x => x.RequestId == requestId).OrderBy(x => x.LineNo).ToListAsync(cancellationToken).ConfigureAwait(false);

    /// <summary>Requests sent from a store of the unit or its sub-units, or addressed to one of their stores (so the consignee sees them too).</summary>
    public async Task<IReadOnlyList<TransferRequest>> ListAsync(TransferFilter filter, CancellationToken cancellationToken)
    {
        var all = await db.Units.AsNoTracking().Select(u => new { u.Id, u.ParentUnitId }).ToListAsync(cancellationToken).ConfigureAwait(false);
        var units = new List<Guid> { filter.UnitId };
        for (var i = 0; i < units.Count; i++)
        {
            units.AddRange(all.Where(u => u.ParentUnitId == units[i]).Select(u => u.Id));
        }

        var query = db.TransferRequests.AsNoTracking()
            .Where(x => units.Contains(x.UnitId) || db.Stores.Any(s => s.Id == x.ToStoreId && units.Contains(s.UnitId)));
        if (filter.StatusCode is { } status)
        {
            query = query.Where(x => x.StatusCode == status);
        }

        return await query.OrderByDescending(x => x.RequestedAt).Take(500).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<TransferRequest>> ListAwaitingAcknowledgementAsync(CancellationToken cancellationToken) =>
        await db.TransferRequests.AsNoTracking().Where(x => x.StatusCode == TransferRequestStatuses.InTransit && x.CarrierSignedAt != null).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<bool> HasAckDiscrepancyAsync(string transferNumber, CancellationToken cancellationToken)
    {
        var marker = $"Transfer {transferNumber}: no acknowledgement";
        return await db.DiscrepancyNotes.AsNoTracking().AnyAsync(n => n.NoteText.StartsWith(marker), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<TransferAvailableItem>> ListAvailableSerialsAsync(Guid storeId, Guid itemTypeId, Guid exceptRequestId, CancellationToken cancellationToken) =>
        await (from h in db.Holdings.AsNoTracking()
               join s in db.SerializedItems.AsNoTracking() on h.SerializedItemId equals s.Id
               where h.StoreId == storeId && h.ItemTypeId == itemTypeId && h.PresenceCode == HoldingPresences.InStore && h.Quantity > 0
                     && h.AssignedPersonId == null && h.AssignedTeamId == null && s.ChargeStatusCode == ChargeStatuses.OnCharge
                     && !db.IssueReservations.Any(r => r.SerializedItemId == s.Id && r.StateCode == ReservationStates.Active)
                     && !db.DutyIssueLines.Any(l => l.SerializedItemId == s.Id && LiveDutyStatuses.Contains(l.StatusCode))
                     && !db.RepairFlows.Any(f => f.SerializedItemId == s.Id && f.ClosedAt == null && f.StageCode != "DEMAND_APPROVED" && f.StageCode != "AT_WORKSHOP")
                     && !db.TransferLines.Any(l => l.SerializedItemId == s.Id && l.RequestId != exceptRequestId
                         && db.TransferRequests.Any(r => r.Id == l.RequestId && OpenStatuses.Contains(r.StatusCode)))
               orderby s.SerialNumber
               select new TransferAvailableItem(s.Id, s.SerialNumber, null, null, 1)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<TransferAvailableItem>> ListAvailableLotsAsync(Guid storeId, Guid itemTypeId, CancellationToken cancellationToken) =>
        await (from h in db.Holdings.AsNoTracking()
               join l in db.Lots.AsNoTracking() on h.LotId equals l.Id
               where h.StoreId == storeId && h.ItemTypeId == itemTypeId && h.PresenceCode == HoldingPresences.InStore && h.Quantity > 0
                     && h.AssignedPersonId == null && h.AssignedTeamId == null
               orderby l.LotNumber
               select new TransferAvailableItem(null, null, l.Id, l.LotNumber, h.Quantity)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<bool> IsSerialOnOpenTransferAsync(Guid serializedItemId, Guid exceptRequestId, CancellationToken cancellationToken) =>
        await db.TransferLines.AsNoTracking().AnyAsync(
            l => l.SerializedItemId == serializedItemId && l.RequestId != exceptRequestId && db.TransferRequests.Any(r => r.Id == l.RequestId && OpenStatuses.Contains(r.StatusCode)),
            cancellationToken).ConfigureAwait(false);

    public Task<TransferRequest?> FindReturnedRequestAsync(Guid returningRequestId, CancellationToken cancellationToken) =>
        db.TransferRequests.FirstOrDefaultAsync(
            x => db.TransferRequests.Any(r => r.Id == returningRequestId && r.ReturnsRequestId == x.Id), cancellationToken);
}
