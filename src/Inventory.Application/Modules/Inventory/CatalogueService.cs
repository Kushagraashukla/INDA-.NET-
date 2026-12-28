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
            AssignmentModeCode = ParseMode(command.AssignmentModeCode),
        };
        data.Add(category);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return category.Id;
    }

    /// <summary>Changes who a category may be issued to (INDIVIDUAL, TEAM or EITHER). Applies to later issues only.</summary>
    public async Task SetCategoryAssignmentModeAsync(Guid categoryId, string modeCode, CancellationToken cancellationToken)
    {
        await access.DemandInstallationWideAsync(PermissionCatalog.CatalogueManage, cancellationToken).ConfigureAwait(false);
        var category = Guard.Found(await data.FindCategoryAsync(categoryId, cancellationToken).ConfigureAwait(false), "Category", categoryId);
        category.AssignmentModeCode = ParseMode(modeCode);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static string ParseMode(string? code)
    {
        var mode = string.IsNullOrWhiteSpace(code) ? AssignmentModes.Either : code.Trim().ToUpperInvariant();
        Guard.Rule(AssignmentModes.All.Contains(mode), "inv.category.assignment_mode", "The assignment mode must be INDIVIDUAL, TEAM or EITHER.");
        return mode;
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
        return await CreateItemTypeCoreAsync(command, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Creates an item type with every catalogue check (active category, unit of measure, unique code, tracking rules) but no permission check:
    /// the caller has authorized the user (catalogue managers, or the Quartermaster's receipt-only permission).
    /// </summary>
    public async Task<Guid> CreateItemTypeCoreAsync(CreateItemType command, CancellationToken cancellationToken)
    {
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
            SerialPolicyCode = command.SerialPolicyCode ?? SerialPolicies.DefaultFor(command.TrackingModeCode),
            IsLotTracked = command.IsLotTracked,
            IsConsumable = command.IsConsumable,
            RequiresCaseReturn = command.RequiresCaseReturn,
            UnitOfMeasureValueId = command.UnitOfMeasureValueId,
            IsControlled = command.IsControlled,
        };
        Guard.Rule(!await data.ItemNomenclatureExistsAsync(command.CategoryId, itemType.Nomenclature, cancellationToken).ConfigureAwait(false),
            "inv.item_type.duplicate_nomenclature", $"'{itemType.Nomenclature}' already exists in this category.");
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
    public async Task<Guid> RegisterSerializedItemAsync(Guid itemTypeId, string serialNumber, string? remarks, CancellationToken cancellationToken, Guid? receivingUnitId = null,
        string? chcNumber = null, string? manufacturerSerial = null)
    {
        await DemandRegistrationAsync(receivingUnitId, cancellationToken).ConfigureAwait(false);
        // The write lock is taken first, so the next Asset ID is read and used under the same lock; the unique index is the second safeguard.
        return await unitOfWork.ExecuteInTransactionAsync(
            ct => RegisterSerializedItemCoreAsync(itemTypeId, serialNumber, remarks, chcNumber, manufacturerSerial, ct), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Registers a serial number (and, when the model has a prefix, allocates its permanent Asset ID) without checking permissions.
    /// The caller has authorized the user and runs this inside a write transaction (the Workflow 5 receipt voucher does).
    /// </summary>
    public async Task<Guid> RegisterSerializedItemCoreAsync(Guid itemTypeId, string? serialNumber, string? remarks, string? chcNumber, string? manufacturerSerial, CancellationToken ct)
    {
        var itemType = await RequireActiveItemTypeAsync(itemTypeId, ct).ConfigureAwait(false);
        Guard.Rule(itemType.IsSerialized, "inv.serialized_item.type", $"Item type '{itemType.ItemCode}' is not serialized.");

        // OPTIONAL policy: a missing manufacturer serial is allowed, but the asset still gets its own record and permanent Asset ID, which then also
        // serves as its serial number (serial_number is unique and not empty).
        var generate = string.IsNullOrWhiteSpace(serialNumber) && itemType.SerialPolicyCode == SerialPolicies.Optional;
        Guard.Rule(!generate || itemType.AssetPrefix is not null, "inv.serialized_item.asset_prefix",
            $"'{itemType.ItemCode}' has no Asset ID prefix yet, so an item without a serial number cannot be identified.");
        var serial = generate ? string.Empty : Guard.Required(serialNumber, "Serial number");
        var chc = Guard.Optional(chcNumber);
        Guard.Rule(generate || !await data.SerialNumberExistsAsync(itemTypeId, serial, ct).ConfigureAwait(false),
            "inv.serialized_item.duplicate_serial", $"Serial number '{serial}' is already registered for this item type.");
        if (chc is not null)
        {
            Guard.Rule(!await data.ChcNumberExistsAsync(itemTypeId, chc, Guid.Empty, ct).ConfigureAwait(false),
                "inv.serialized_item.duplicate_chc", $"CHC number '{chc}' is already used by another item of this model.");
        }

        var item = new SerializedItem
        {
            ItemTypeId = itemTypeId,
            SerialNumber = serial,
            Remarks = Guard.Optional(remarks),
            ChcNumber = chc,
            ManufacturerSerial = Guard.Optional(manufacturerSerial),
        };
        if (itemType.AssetPrefix is { } prefix)
        {
            item.AssetId = await NextAssetIdAsync(prefix, ct).ConfigureAwait(false);
        }

        if (generate)
        {
            item.SerialNumber = item.AssetId!;
        }

        data.Add(item);
        await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
        return item.Id;
    }

    /// <summary>Creates a lot for the item type. No permission check; the caller authorizes and runs it in a write transaction.</summary>
    public async Task<Guid> RegisterLotCoreAsync(Guid itemTypeId, string lotNumber, CancellationToken ct)
    {
        var itemType = await RequireActiveItemTypeAsync(itemTypeId, ct).ConfigureAwait(false);
        Guard.Rule(itemType.IsLotTracked, "inv.lot.type", $"Item type '{itemType.ItemCode}' is not lot-tracked.");
        var number = Guard.Required(lotNumber, "Lot number");
        var lot = new Lot { ItemTypeId = itemTypeId, LotNumber = number };
        data.Add(lot);
        await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
        return lot.Id;
    }

    private const int MaxAssetSequence = 999_999;

    private async Task<string> NextAssetIdAsync(string prefix, CancellationToken cancellationToken)
    {
        var last = await data.LastAssetIdAsync(prefix, cancellationToken).ConfigureAwait(false);
        var next = 1;
        if (last is not null && int.TryParse(last[(prefix.Length + 1)..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n))
        {
            next = n + 1;
        }

        Guard.Rule(next <= MaxAssetSequence, "inv.asset_id.exhausted", $"Asset ID numbers for '{prefix}' are used up.");
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{prefix}/{next:D6}");
    }

    /// <summary>
    /// Sets the Asset ID classification prefix of a serialized model (once; <c>CCC/MMM</c>) and gives every existing item of the model
    /// its permanent Asset ID in registration order. Existing Asset IDs are never regenerated.
    /// </summary>
    public async Task<AssetPrefixResult> SetAssetPrefixAsync(Guid itemTypeId, string prefix, CancellationToken cancellationToken)
    {
        await access.DemandInstallationWideAsync(PermissionCatalog.CatalogueManage, cancellationToken).ConfigureAwait(false);
        return await SetAssetPrefixCoreAsync(itemTypeId, prefix, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Sets the Asset ID prefix without a permission check; the caller has authorized the user (see <see cref="SetAssetPrefixAsync"/> for the rules).</summary>
    public async Task<AssetPrefixResult> SetAssetPrefixCoreAsync(Guid itemTypeId, string prefix, CancellationToken cancellationToken)
    {
        var code = Guard.Required(prefix, "Asset prefix").ToUpperInvariant();
        Guard.Rule(System.Text.RegularExpressions.Regex.IsMatch(code, "^[A-Z]{3}/[A-Z0-9]{3}$", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1)),
            "inv.asset_prefix.format", "The prefix must look like RFL/INS: three letters, a slash, three letters or digits.");

        return await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var itemType = Guard.Found(await data.FindItemTypeAsync(itemTypeId, ct).ConfigureAwait(false), "Item type", itemTypeId);
            Guard.Rule(itemType.IsSerialized, "inv.asset_prefix.type", "Only individually tracked (serialized) item types get Asset IDs.");
            Guard.Rule(itemType.AssetPrefix is null, "inv.asset_prefix.already_set", "The prefix is already set. Existing Asset IDs are permanent and are not regenerated.");
            Guard.Rule(!await data.AssetPrefixExistsAsync(code, ct).ConfigureAwait(false), "inv.asset_prefix.duplicate", $"The prefix '{code}' is already used by another model.");

            itemType.AssetPrefix = code;
            var assigned = 0;
            foreach (var item in await data.ItemsWithoutAssetIdAsync(itemTypeId, ct).ConfigureAwait(false))
            {
                item.AssetId = await NextAssetIdAsync(code, ct).ConfigureAwait(false);
                assigned++;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
            }

            await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
            return new AssetPrefixResult(code, assigned);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Changes an individually tracked model between REQUIRED and OPTIONAL manufacturer serials. Existing items keep their serial numbers and Asset IDs;
    /// a quantity-tracked model cannot be given serial numbers. An OPTIONAL model needs its Asset ID prefix first, because every asset still gets an Asset ID.
    /// </summary>
    public async Task SetSerialPolicyAsync(Guid itemTypeId, SetSerialPolicy command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await access.DemandInstallationWideAsync(PermissionCatalog.CatalogueManage, cancellationToken).ConfigureAwait(false);
        var itemType = Guard.Found(await data.FindItemTypeAsync(itemTypeId, cancellationToken).ConfigureAwait(false), "Item type", itemTypeId);
        itemType.SerialPolicyCode = command.SerialPolicyCode;
        var violations = itemType.GetTrackingRuleViolations();
        Guard.Rule(violations.Count == 0, "inv.item_type.serial_policy", string.Join(" ", violations));
        Guard.Rule(itemType.SerialPolicyCode != SerialPolicies.Optional || itemType.AssetPrefix is not null, "inv.item_type.serial_policy_prefix",
            "Set the Asset ID prefix first: assets without a manufacturer serial are identified by their Asset ID.");
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Manufacturer, calibre and description of a model (catalogue information only).</summary>
    public async Task UpdateItemTypeDetailsAsync(Guid itemTypeId, UpdateItemTypeDetails details, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(details);
        await access.DemandInstallationWideAsync(PermissionCatalog.CatalogueManage, cancellationToken).ConfigureAwait(false);
        var itemType = Guard.Found(await data.FindItemTypeAsync(itemTypeId, cancellationToken).ConfigureAwait(false), "Item type", itemTypeId);
        itemType.Manufacturer = Guard.Optional(details.Manufacturer);
        itemType.Calibre = Guard.Optional(details.Calibre);
        itemType.Description = Guard.Optional(details.Description);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>CHC number (unique within the model) and manufacturer serial of one item. Never touches the Asset ID or the serial number.</summary>
    public async Task UpdateItemIdentificationAsync(Guid serializedItemId, UpdateItemIdentification update, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(update);
        await access.DemandInstallationWideAsync(PermissionCatalog.CatalogueManage, cancellationToken).ConfigureAwait(false);
        var item = Guard.Found(await data.FindSerializedItemAsync(serializedItemId, cancellationToken).ConfigureAwait(false), "Serialized item", serializedItemId);
        var chc = Guard.Optional(update.ChcNumber);
        if (chc is not null)
        {
            Guard.Rule(!await data.ChcNumberExistsAsync(item.ItemTypeId, chc, item.Id, cancellationToken).ConfigureAwait(false),
                "inv.serialized_item.duplicate_chc", $"CHC number '{chc}' is already used by another item of this model.");
        }

        item.ChcNumber = chc;
        item.ManufacturerSerial = Guard.Optional(update.ManufacturerSerial);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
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
