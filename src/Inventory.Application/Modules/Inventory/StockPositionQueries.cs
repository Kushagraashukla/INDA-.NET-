using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Organization;
using Inventory.Domain.Modules.Inventory;

namespace Inventory.Application.Modules.Inventory;

/// <summary>
/// Read-only current stock position from the holdings projection: by store (physical location)
/// or by owner unit (ownership). Facets stay separate in the detailed listing.
/// </summary>
public sealed class StockPositionQueries(IInventoryData data, IOrganizationData organization, IAccessControl access)
{
    public async Task<IReadOnlyList<HoldingView>> GetStoreHoldingsAsync(Guid storeId, CancellationToken cancellationToken)
    {
        await DemandForStoreAsync(storeId, cancellationToken).ConfigureAwait(false);
        return await data.GetHoldingsAsync(new HoldingFilter(StoreId: storeId), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<StockPositionLine>> GetStoreStockPositionAsync(Guid storeId, CancellationToken cancellationToken)
    {
        await DemandForStoreAsync(storeId, cancellationToken).ConfigureAwait(false);
        return Summarize(await data.GetHoldingsAsync(new HoldingFilter(StoreId: storeId), cancellationToken).ConfigureAwait(false));
    }

    public async Task<IReadOnlyList<StockPositionLine>> GetOwnedStockPositionAsync(Guid ownerUnitId, CancellationToken cancellationToken)
    {
        await access.DemandAnywhereAsync(PermissionCatalog.StockView, cancellationToken).ConfigureAwait(false);
        return Summarize(await data.GetHoldingsAsync(new HoldingFilter(OwnerUnitId: ownerUnitId), cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Totals per item type split by presence (in store / out on duty / away for maintenance).</summary>
    public static IReadOnlyList<StockPositionLine> Summarize(IEnumerable<HoldingView> holdings) =>
        holdings
            .GroupBy(h => (h.ItemTypeId, h.ItemCode, h.Nomenclature, h.TrackingModeCode))
            .Select(g => new StockPositionLine(
                g.Key.ItemTypeId,
                g.Key.ItemCode,
                g.Key.Nomenclature,
                g.Key.TrackingModeCode,
                g.Where(h => h.PresenceCode == HoldingPresences.InStore && h.AssignedPersonId is null && h.AssignedTeamId is null).Sum(h => h.Quantity),
                g.Where(h => h.PresenceCode == HoldingPresences.OutOnDuty).Sum(h => h.Quantity),
                g.Where(h => h.PresenceCode == HoldingPresences.AwayForMaintenance).Sum(h => h.Quantity),
                g.Where(h => h.PresenceCode == HoldingPresences.InStore && (h.AssignedPersonId is not null || h.AssignedTeamId is not null)).Sum(h => h.Quantity)))
            .OrderBy(l => l.ItemCode, StringComparer.OrdinalIgnoreCase)
            .ToList();

    private async Task DemandForStoreAsync(Guid storeId, CancellationToken cancellationToken)
    {
        _ = Guard.Found(await organization.FindStoreAsync(storeId, cancellationToken).ConfigureAwait(false), "Store", storeId);
        await access.DemandAnywhereAsync(PermissionCatalog.StockView, cancellationToken).ConfigureAwait(false);
    }
}
