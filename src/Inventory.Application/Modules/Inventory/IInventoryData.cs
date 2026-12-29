using Inventory.Domain.Modules.Inventory;

namespace Inventory.Application.Modules.Inventory;

/// <summary>Persistence port of the Inventory module. <c>Find…</c> methods return tracked entities.</summary>
public interface IInventoryData
{
    Task<ItemCategory?> FindCategoryAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> CategoryCodeExistsAsync(string categoryCode, CancellationToken cancellationToken);

    /// <summary>Ancestors of a category, parent first; empty for a top-level category.</summary>
    Task<IReadOnlyList<Guid>> GetCategoryAncestorIdsAsync(Guid categoryId, CancellationToken cancellationToken);

    Task<ItemType?> FindItemTypeAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> ItemCodeExistsAsync(string itemCode, CancellationToken cancellationToken);

    /// <summary>Whether an item type with the same nomenclature (ignoring case and surrounding spaces) already exists in the category.</summary>
    Task<bool> ItemNomenclatureExistsAsync(Guid categoryId, string nomenclature, CancellationToken cancellationToken);

    Task<SerializedItem?> FindSerializedItemAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> SerialNumberExistsAsync(Guid itemTypeId, string serialNumber, CancellationToken cancellationToken);

    Task<bool> IdentifierExistsAsync(Guid identifierTypeValueId, string identifierValue, CancellationToken cancellationToken);

    Task<bool> ItemHasIdentifierTypeAsync(Guid serializedItemId, Guid identifierTypeValueId, CancellationToken cancellationToken);

    Task<bool> LotNumberExistsAsync(Guid itemTypeId, string lotNumber, CancellationToken cancellationToken);

    Task<IReadOnlyList<ItemAuthorization>> GetAuthorizationsAsync(Guid unitId, Guid itemTypeId, CancellationToken cancellationToken);

    Task<ItemAuthorization?> FindAuthorizationAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Current holdings matching the filter (read-only projection).</summary>
    Task<IReadOnlyList<HoldingView>> GetHoldingsAsync(HoldingFilter filter, CancellationToken cancellationToken);

    Task<Lot?> FindLotAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Additional identifier of a serialized item (tracked), e.g. for an identifier correction.</summary>
    Task<ItemIdentifier?> FindIdentifierAsync(Guid serializedItemId, Guid identifierTypeValueId, CancellationToken cancellationToken);

    Task<ItemImage?> FindImageAsync(Guid itemTypeId, CancellationToken cancellationToken);

    /// <summary>Ids of every individually tracked item, in registration order (the legacy Asset ID backfill walks these).</summary>
    /// <summary>Serialized items whose serial number is one of <paramref name="serials"/> (any model), for the print formats.</summary>
    Task<IReadOnlyList<SerialLookup>> ItemsBySerialAsync(IReadOnlyCollection<string> serials, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> SerializedItemIdsAsync(CancellationToken cancellationToken);

    Task<int> LotCountAsync(CancellationToken cancellationToken);

    Task<bool> AssetPrefixExistsAsync(string prefix, CancellationToken cancellationToken);

    /// <summary>Highest Asset ID issued under <paramref name="prefix"/> (fixed-width sequence, so text order is numeric order); null if none.</summary>
    Task<string?> LastAssetIdAsync(string prefix, CancellationToken cancellationToken);

    /// <summary>Items of the type that have no Asset ID yet, oldest first (GUID v7 order = registration order).</summary>
    Task<IReadOnlyList<SerializedItem>> ItemsWithoutAssetIdAsync(Guid itemTypeId, CancellationToken cancellationToken);

    Task<bool> ChcNumberExistsAsync(Guid itemTypeId, string chcNumber, Guid exceptItemId, CancellationToken cancellationToken);

    void Add(object entity);
}
