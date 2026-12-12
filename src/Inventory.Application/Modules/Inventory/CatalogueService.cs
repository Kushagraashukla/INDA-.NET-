using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Organization;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Organization;

namespace Inventory.Application.Modules.Inventory;

/// <summary>
/// Item catalogue use cases: categories, item types (three tracking modes, ADR-07), serialized
/// item register, additional identifiers, lots and authorized holdings. Holdings themselves are
/// never edited here; they change only by posting ledger movements (Transactions).
/// </summary>
public sealed class CatalogueService(
    IInventoryData data,
    IOrganizationData organization,
    IAdministrationReader administration,
    IAccessControl access,
    IUnitOfWork unitOfWork)
{
    public async Task<Guid> CreateCategoryAsync(CreateItemCategory command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await access.DemandInstallationWideAsync(PermissionCatalog.CatalogueManage, cancellationToken).ConfigureAwait(false);

        var code = Guard.Required(command.CategoryCode, "Category code");
        Guard.Rule(!await data.CategoryCodeExistsAsync(code, cancellationToken).ConfigureAwait(false),
            "inv.category.duplicate_code", $"Category code '{code}' is already used.");
        if (command.ParentCategoryId is { } parentId)
        {
            var parent = Guard.Found(await data.FindCategoryAsync(parentId, cancellationToken).ConfigureAwait(false), "Category", parentId);
            Guard.Rule(parent.IsActive, "inv.category.inactive", $"Category '{parent.CategoryCode}' is not active.");
        }

        var category = new ItemCategory
        {
            CategoryCode = code,
            Name = Guard.Required(command.Name, "Name"),
            NameLocal = Guard.Optional(command.NameLocal),
            ParentCategoryId = command.ParentCategoryId,
            SortOrder = command.SortOrder,
        };
        data.Add(category);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return category.Id;
    }

    /// <summary>Moves a category; refused if the new parent is the category itself or one of its descendants.</summary>
    public async Task MoveCategoryAsync(Guid categoryId, Guid? newParentCategoryId, CancellationToken cancellationToken)
    {
        await access.DemandInstallationWideAsync(PermissionCatalog.CatalogueManage, cancellationToken).ConfigureAwait(false);
        var category = Guard.Found(await data.FindCategoryAsync(categoryId, cancellationToken).ConfigureAwait(false), "Category", categoryId);
        if (newParentCategoryId is { } parentId)
        {
            Guard.Found(await data.FindCategoryAsync(parentId, cancellationToken).ConfigureAwait(false), "Category", parentId);
            var ancestors = await data.GetCategoryAncestorIdsAsync(parentId, cancellationToken).ConfigureAwait(false);
            Guard.Rule(!UnitHierarchy.WouldCreateCycle(categoryId, parentId, ancestors),
                "inv.category.cycle", "A category cannot be placed under itself or under one of its own sub-categories.");
        }

        category.ParentCategoryId = newParentCategoryId;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<Guid> CreateItemTypeAsync(CreateItemType command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await access.DemandInstallationWideAsync(PermissionCatalog.CatalogueManage, cancellationToken).ConfigureAwait(false);

        var category = Guard.Found(await data.FindCategoryAsync(command.CategoryId, cancellationToken).ConfigureAwait(false), "Category", command.CategoryId);
        Guard.Rule(category.IsActive, "inv.category.inactive", $"Category '{category.CategoryCode}' is not active.");
        Guard.Rule(await administration.IsActiveLookupValueAsync(command.UnitOfMeasureValueId, LookupLists.UnitOfMeasure, cancellationToken).ConfigureAwait(false),
            "inv.item_type.unit_of_measure", "The unit of measure is not an active value of the UNIT_OF_MEASURE list.");

        var code = Guard.Required(command.ItemCode, "Item code");
        Guard.Rule(!await data.ItemCodeExistsAsync(code, cancellationToken).ConfigureAwait(false),
            "inv.item_type.duplicate_code", $"Item code '{code}' is already used.");

        var itemType = new ItemType
        {
            CategoryId = command.CategoryId,
            ItemCode = code,
            Nomenclature = Guard.Required(command.Nomenclature, "Nomenclature"),
            NomenclatureLocal = Guard.Optional(command.NomenclatureLocal),
            PartNumber = Guard.Optional(command.PartNumber),
            TrackingModeCode = command.TrackingModeCode,
            IsLotTracked = command.IsLotTracked,
            IsConsumable = command.IsConsumable,
            RequiresCaseReturn = command.RequiresCaseReturn,
            UnitOfMeasureValueId = command.UnitOfMeasureValueId,
            IsControlled = command.IsControlled,
        };
        var violations = itemType.GetTrackingRuleViolations();
        Guard.Rule(violations.Count == 0, "inv.item_type.tracking", string.Join(" ", violations));
        Guard.Rule(!itemType.IsControlled || itemType.IsSerialized || itemType.IsLotTracked,
            "inv.item_type.controlled_tracking", "A controlled item must be tracked by serial number or by lot.");

        data.Add(itemType);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return itemType.Id;
    }

    /// <summary>
    /// Adds a serialized item to the register in <c>PENDING</c> charge status; it is taken on
    /// charge by posting its receipt/opening document (Transactions).
    /// </summary>
    /// <remarks>
    /// Allowed to catalogue managers, and — for receiving existing catalogue items — to anyone who may
    /// create documents in <paramref name="receivingUnitId"/>. That path registers serial numbers only;
    /// it never creates or changes item types or categories.
    /// </remarks>
    public async Task<Guid> RegisterSerializedItemAsync(Guid itemTypeId, string serialNumber, string? remarks, CancellationToken cancellationToken, Guid? receivingUnitId = null)
    {
        await DemandRegistrationAsync(receivingUnitId, cancellationToken).ConfigureAwait(false);
        var itemType = await RequireActiveItemTypeAsync(itemTypeId, cancellationToken).ConfigureAwait(false);
        Guard.Rule(itemType.IsSerialized, "inv.serialized_item.type", $"Item type '{itemType.ItemCode}' is not serialized.");

        var serial = Guard.Required(serialNumber, "Serial number");
        Guard.Rule(!await data.SerialNumberExistsAsync(itemTypeId, serial, cancellationToken).ConfigureAwait(false),
            "inv.serialized_item.duplicate_serial", $"Serial number '{serial}' is already registered for this item type.");

        var item = new SerializedItem { ItemTypeId = itemTypeId, SerialNumber = serial, Remarks = Guard.Optional(remarks) };
        data.Add(item);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return item.Id;
    }

    /// <summary>
    /// Records an additional identifier (e.g. chassis number). Allowed only while the item is
    /// <c>PENDING</c>; afterwards identifiers change only through an identifier correction (PD-15).
    /// </summary>
    public async Task<Guid> AddIdentifierAsync(Guid serializedItemId, Guid identifierTypeValueId, string identifierValue, CancellationToken cancellationToken)
    {
        await access.DemandInstallationWideAsync(PermissionCatalog.CatalogueManage, cancellationToken).ConfigureAwait(false);
        var item = Guard.Found(await data.FindSerializedItemAsync(serializedItemId, cancellationToken).ConfigureAwait(false), "Serialized item", serializedItemId);
        Guard.Rule(item.ChargeStatusCode == ChargeStatuses.Pending, "inv.identifier.not_pending",
            "Identifiers of an item already on charge change only through an identifier correction document.");
        Guard.Rule(await administration.IsActiveLookupValueAsync(identifierTypeValueId, LookupLists.IdentifierType, cancellationToken).ConfigureAwait(false),
            "inv.identifier.type", "The identifier type is not an active value of the IDENTIFIER_TYPE list.");
        Guard.Rule(!await data.ItemHasIdentifierTypeAsync(serializedItemId, identifierTypeValueId, cancellationToken).ConfigureAwait(false),
            "inv.identifier.type_exists", "The item already has an identifier of this type.");

        var value = Guard.Required(identifierValue, "Identifier value");
        Guard.Rule(!await data.IdentifierExistsAsync(identifierTypeValueId, value, cancellationToken).ConfigureAwait(false),
            "inv.identifier.duplicate", $"Identifier '{value}' is already recorded for another item.");

        var identifier = new ItemIdentifier { SerializedItemId = serializedItemId, IdentifierTypeValueId = identifierTypeValueId, IdentifierValue = value };
        data.Add(identifier);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return identifier.Id;
    }

    /// <remarks>Same authorization as <see cref="RegisterSerializedItemAsync"/> (lot numbers arrive with a receipt).</remarks>
    public async Task<Guid> CreateLotAsync(CreateLot command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await DemandRegistrationAsync(command.ReceivingUnitId, cancellationToken).ConfigureAwait(false);
        var itemType = await RequireActiveItemTypeAsync(command.ItemTypeId, cancellationToken).ConfigureAwait(false);
        Guard.Rule(itemType.IsLotTracked, "inv.lot.type", $"Item type '{itemType.ItemCode}' is not lot-tracked.");
        Guard.Rule(command.ExpiryDate is null || command.ManufactureDate is null || command.ExpiryDate >= command.ManufactureDate,
            "inv.lot.expiry", "The expiry date cannot be before the manufacture date.");

        var number = Guard.Required(command.LotNumber, "Lot number");
        Guard.Rule(!await data.LotNumberExistsAsync(command.ItemTypeId, number, cancellationToken).ConfigureAwait(false),
            "inv.lot.duplicate_number", $"Lot number '{number}' is already registered for this item type.");

        var lot = new Lot
        {
            ItemTypeId = command.ItemTypeId,
            LotNumber = number,
            ManufactureDate = command.ManufactureDate,
            ExpiryDate = command.ExpiryDate,
            Remarks = Guard.Optional(command.Remarks),
        };
        data.Add(lot);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return lot.Id;
    }

    /// <summary>Catalogue managers always; otherwise document makers of the receiving unit (serials and lots only).</summary>
    private async Task DemandRegistrationAsync(Guid? receivingUnitId, CancellationToken cancellationToken)
    {
        if (receivingUnitId is not { } unitId)
        {
            await access.DemandInstallationWideAsync(PermissionCatalog.CatalogueManage, cancellationToken).ConfigureAwait(false);
            return;
        }

        try
        {
            await access.DemandInstallationWideAsync(PermissionCatalog.CatalogueManage, cancellationToken).ConfigureAwait(false);
        }
        catch (AccessDeniedException)
        {
            await access.DemandAsync(PermissionCatalog.DocumentCreate, unitId, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Records an authorized holding (entitlement); periods for one unit and item type may not overlap.</summary>
    public async Task<Guid> SetAuthorizationAsync(SetAuthorization command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await access.DemandAsync(PermissionCatalog.AuthorizationManage, command.UnitId, cancellationToken).ConfigureAwait(false);
        Guard.Found(await organization.FindUnitAsync(command.UnitId, cancellationToken).ConfigureAwait(false), "Unit", command.UnitId);
        await RequireActiveItemTypeAsync(command.ItemTypeId, cancellationToken).ConfigureAwait(false);
        Guard.Rule(command.AuthorizedQuantity >= 0, "inv.authorization.quantity", "The authorized quantity cannot be negative.");
        Guard.Period(command.EffectiveFrom, command.EffectiveTo, "Authorization");

        var existing = await data.GetAuthorizationsAsync(command.UnitId, command.ItemTypeId, cancellationToken).ConfigureAwait(false);
        Guard.Rule(!existing.Any(a => a.Overlaps(command.EffectiveFrom, command.EffectiveTo)),
            "inv.authorization.overlap", "The period overlaps an existing authorization for this unit and item type. End that one first.");

        var authorization = new ItemAuthorization
        {
            UnitId = command.UnitId,
            ItemTypeId = command.ItemTypeId,
            AuthorizedQuantity = command.AuthorizedQuantity,
            EffectiveFrom = command.EffectiveFrom,
            EffectiveTo = command.EffectiveTo,
            AuthorityReference = Guard.Optional(command.AuthorityReference),
            Remarks = Guard.Optional(command.Remarks),
        };
        data.Add(authorization);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return authorization.Id;
    }

    public async Task EndAuthorizationAsync(Guid authorizationId, DateOnly effectiveTo, CancellationToken cancellationToken)
    {
        var authorization = Guard.Found(await data.FindAuthorizationAsync(authorizationId, cancellationToken).ConfigureAwait(false), "Authorization", authorizationId);
        await access.DemandAsync(PermissionCatalog.AuthorizationManage, authorization.UnitId, cancellationToken).ConfigureAwait(false);
        Guard.Period(authorization.EffectiveFrom, effectiveTo, "Authorization");
        Guard.Rule(authorization.EffectiveTo is null || effectiveTo <= authorization.EffectiveTo,
            "inv.authorization.extend", "Record a new authorization to extend the period.");

        authorization.EffectiveTo = effectiveTo;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<ItemType> RequireActiveItemTypeAsync(Guid itemTypeId, CancellationToken cancellationToken)
    {
        var itemType = Guard.Found(await data.FindItemTypeAsync(itemTypeId, cancellationToken).ConfigureAwait(false), "Item type", itemTypeId);
        Guard.Rule(itemType.IsActive, "inv.item_type.inactive", $"Item type '{itemType.ItemCode}' is not active.");
        return itemType;
    }
}
