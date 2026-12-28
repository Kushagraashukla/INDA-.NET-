using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Inventory;
using Inventory.Domain.Modules.Inventory;

namespace Inventory.Application.Modules.Receipts;

/// <summary>
/// Lets the Quartermaster add an item that is not yet in the catalogue without leaving the expected-receipt form. It needs only the narrow
/// <c>rcp.catalogue.create</c> permission (not catalogue management), creates a plain item (no lot, not consumable) through the same catalogue rules
/// (active category, unit of measure, unique code, no duplicate name in the category, tracking rules) and can set the Asset ID prefix of an
/// individually tracked model. It cannot change or retire anything that exists.
/// </summary>
public sealed class ReceiptItemService(CatalogueService catalogue, IInventoryData inventory, IAccessControl access, IUnitOfWork unitOfWork)
{
    public Task<ReceiptItemCreated> CreateAsync(CreateReceiptItem command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await access.DemandAsync(PermissionCatalog.ReceiptCatalogueCreate, command.UnitId, ct).ConfigureAwait(false);
            Guard.Rule(SerialPolicies.All.Contains(command.SerialPolicyCode), "rcp.item.policy", "Choose how the item is tracked.");
            var serialized = command.SerialPolicyCode != SerialPolicies.None;
            var id = await catalogue.CreateItemTypeCoreAsync(new CreateItemType(
                command.CategoryId, command.ItemCode, command.Nomenclature, command.NomenclatureLocal, command.PartNumber,
                serialized ? TrackingModes.Serialized : TrackingModes.Quantity, false, false, false, command.UnitOfMeasureValueId, command.IsControlled && serialized, command.SerialPolicyCode), ct).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(command.AssetPrefix))
            {
                Guard.Rule(serialized, "rcp.item.prefix", "Only individually tracked items have an Asset ID prefix.");
                await catalogue.SetAssetPrefixCoreAsync(id, command.AssetPrefix, ct).ConfigureAwait(false);
            }

            Guard.Rule(command.SerialPolicyCode != SerialPolicies.Optional || !string.IsNullOrWhiteSpace(command.AssetPrefix), "rcp.item.prefix_needed",
                "An item without manufacturer serial numbers is identified by its Asset ID, so it needs an Asset ID prefix (for example SNP/KNF).");
            var type = Guard.Found(await inventory.FindItemTypeAsync(id, ct).ConfigureAwait(false), "Item type", id);
            return new ReceiptItemCreated(type.Id, type.ItemCode, type.Nomenclature, type.TrackingModeCode, type.SerialPolicyCode);
        }, cancellationToken);
    }
}
