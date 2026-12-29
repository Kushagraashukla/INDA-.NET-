using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;

namespace Inventory.Application.Modules.Inventory;

/// <summary>
/// Individual Weapon Register and record. Read-only; same scope as stock: <c>inv.stock.view</c> on the unit that owns the item
/// (items that never entered stock need the catalogue permission). The audit tab additionally needs <c>aud.view</c>.
/// </summary>
public sealed class WeaponQueries(IWeaponData data, IAccessControl access, AssetIdentityService identity)
{
    public const int MaxRows = 500;

    public async Task<IReadOnlyList<WeaponRow>> ListAsync(Guid ownerUnitId, string? text, Guid? itemTypeId, CancellationToken cancellationToken)
    {
        await access.DemandAsync(PermissionCatalog.StockView, ownerUnitId, cancellationToken).ConfigureAwait(false);
        return await data.ListAsync(ownerUnitId, string.IsNullOrWhiteSpace(text) ? null : text.Trim(), itemTypeId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The Code 128 barcode of a weapon's Asset ID, shown on its record. Same read scope as the record. A valid legacy item that still has no Asset ID is repaired
    /// through the shared identity service (never a second identity), so the record always shows a barcode.
    /// </summary>
    public async Task<Code128Barcode> GetBarcodeAsync(Guid serializedItemId, Guid? viewingUnitId, CancellationToken cancellationToken)
    {
        await DemandReadAsync(serializedItemId, viewingUnitId, cancellationToken).ConfigureAwait(false);

        return (await identity.EnsureAssetIdentityAsync(serializedItemId, cancellationToken).ConfigureAwait(false)).Barcode;
    }

    public async Task<WeaponRecord> GetAsync(Guid serializedItemId, Guid? viewingUnitId, CancellationToken cancellationToken)
    {
        var record = Guard.Found(await data.GetAsync(serializedItemId, cancellationToken).ConfigureAwait(false), "Weapon", serializedItemId);
        await DemandReadAsync(serializedItemId, viewingUnitId, cancellationToken).ConfigureAwait(false);

        IReadOnlyList<WeaponAuditEntry>? audit = null;
        try
        {
            await access.DemandInstallationWideAsync(PermissionCatalog.AuditView, cancellationToken).ConfigureAwait(false);
            audit = await data.AuditAsync(serializedItemId, cancellationToken).ConfigureAwait(false);
        }
        catch (AccessDeniedException)
        {
            // Audit stays hidden for roles without aud.view.
        }

        return record with { HolderPeriods = WeaponHistory.HolderPeriods(record.Movements), Audit = audit, HistoryLimitation = WeaponHistory.Limitation };
    }

    /// <summary>
    /// Read access to one item: stock view on the owning unit, or - for a user working in a unit whose store the item sits in or whose parent unit's store holds it
    /// (a company and its battalion) - stock view on that working unit. Nothing else widens.
    /// </summary>
    private async Task DemandReadAsync(Guid serializedItemId, Guid? viewingUnitId, CancellationToken cancellationToken)
    {
        if (await data.ScopeUnitAsync(serializedItemId, cancellationToken).ConfigureAwait(false) is not { } unitId)
        {
            await access.DemandInstallationWideAsync(PermissionCatalog.CatalogueManage, cancellationToken).ConfigureAwait(false);
            return;
        }

        try
        {
            await access.DemandAsync(PermissionCatalog.StockView, unitId, cancellationToken).ConfigureAwait(false);
        }
        catch (AccessDeniedException) when (viewingUnitId is { } viewing)
        {
            await access.DemandAsync(PermissionCatalog.StockView, viewing, cancellationToken).ConfigureAwait(false);
            if (!await data.HeldWithinScopeOfAsync(serializedItemId, viewing, cancellationToken).ConfigureAwait(false))
            {
                throw;
            }
        }
    }
}
