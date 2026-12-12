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

    void Add(object entity);
}
