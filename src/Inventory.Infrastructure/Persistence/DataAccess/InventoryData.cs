using Inventory.Application.Modules.Inventory;
using Inventory.Domain.Modules.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence.DataAccess;

internal sealed class InventoryData(InventoryDbContext db) : IInventoryData
{
    public Task<ItemCategory?> FindCategoryAsync(Guid id, CancellationToken cancellationToken) =>
        db.ItemCategories.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<bool> CategoryCodeExistsAsync(string categoryCode, CancellationToken cancellationToken) =>
        db.ItemCategories.AnyAsync(e => e.CategoryCode == categoryCode, cancellationToken);

    public Task<IReadOnlyList<Guid>> GetCategoryAncestorIdsAsync(Guid categoryId, CancellationToken cancellationToken) =>
        HierarchyQueries.CategoryAncestorsAsync(db, categoryId, cancellationToken);

    public Task<ItemType?> FindItemTypeAsync(Guid id, CancellationToken cancellationToken) =>
        db.ItemTypes.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<bool> ItemCodeExistsAsync(string itemCode, CancellationToken cancellationToken) =>
        db.ItemTypes.AnyAsync(e => e.ItemCode == itemCode, cancellationToken);

    public Task<SerializedItem?> FindSerializedItemAsync(Guid id, CancellationToken cancellationToken) =>
        db.SerializedItems.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<bool> SerialNumberExistsAsync(Guid itemTypeId, string serialNumber, CancellationToken cancellationToken) =>
        db.SerializedItems.AnyAsync(e => e.ItemTypeId == itemTypeId && e.SerialNumber == serialNumber, cancellationToken);

    public Task<bool> IdentifierExistsAsync(Guid identifierTypeValueId, string identifierValue, CancellationToken cancellationToken) =>
        db.ItemIdentifiers.AnyAsync(e => e.IdentifierTypeValueId == identifierTypeValueId && e.IdentifierValue == identifierValue, cancellationToken);

    public Task<bool> ItemHasIdentifierTypeAsync(Guid serializedItemId, Guid identifierTypeValueId, CancellationToken cancellationToken) =>
        db.ItemIdentifiers.AnyAsync(e => e.SerializedItemId == serializedItemId && e.IdentifierTypeValueId == identifierTypeValueId, cancellationToken);

    public Task<bool> LotNumberExistsAsync(Guid itemTypeId, string lotNumber, CancellationToken cancellationToken) =>
        db.Lots.AnyAsync(e => e.ItemTypeId == itemTypeId && e.LotNumber == lotNumber, cancellationToken);

    public async Task<IReadOnlyList<ItemAuthorization>> GetAuthorizationsAsync(Guid unitId, Guid itemTypeId, CancellationToken cancellationToken) =>
        await db.ItemAuthorizations.AsNoTracking().Where(a => a.UnitId == unitId && a.ItemTypeId == itemTypeId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<ItemAuthorization?> FindAuthorizationAsync(Guid id, CancellationToken cancellationToken) =>
        db.ItemAuthorizations.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public async Task<IReadOnlyList<HoldingView>> GetHoldingsAsync(HoldingFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var holdings = db.Holdings.AsNoTracking();
        if (filter.StoreId is { } storeId)
        {
            holdings = holdings.Where(h => h.StoreId == storeId);
        }

        if (filter.OwnerUnitId is { } ownerUnitId)
        {
            holdings = holdings.Where(h => h.OwnerUnitId == ownerUnitId);
        }

        return await (
            from h in holdings
            join t in db.ItemTypes on h.ItemTypeId equals t.Id
            from s in db.SerializedItems.Where(s => s.Id == h.SerializedItemId).DefaultIfEmpty()
            from l in db.Lots.Where(l => l.Id == h.LotId).DefaultIfEmpty()
            orderby t.ItemCode, s.SerialNumber, l.LotNumber
            select new HoldingView(
                h.Id, h.ItemTypeId, t.ItemCode, t.Nomenclature, t.TrackingModeCode,
                h.SerializedItemId, s.SerialNumber, h.LotId, l.LotNumber,
                h.OwnerUnitId, h.StoreId, h.PresenceCode,
                h.CustodianAppointmentId, h.CustodianPersonId, h.AssignedPersonId, h.AssignedTeamId,
                h.Quantity))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<Lot?> FindLotAsync(Guid id, CancellationToken cancellationToken) =>
        db.Lots.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<ItemIdentifier?> FindIdentifierAsync(Guid serializedItemId, Guid identifierTypeValueId, CancellationToken cancellationToken) =>
        db.ItemIdentifiers.FirstOrDefaultAsync(e => e.SerializedItemId == serializedItemId && e.IdentifierTypeValueId == identifierTypeValueId, cancellationToken);

    public Task<ItemImage?> FindImageAsync(Guid itemTypeId, CancellationToken cancellationToken) =>
        db.ItemImages.FirstOrDefaultAsync(i => i.ItemTypeId == itemTypeId, cancellationToken);

    public void Add(object entity) => db.Add(entity);
}
