namespace Inventory.Application.Modules.Inventory;

public sealed record CreateItemCategory(string CategoryCode, string Name, string? NameLocal, Guid? ParentCategoryId, int SortOrder, string? AssignmentModeCode = null);

public sealed record CreateItemType(
    Guid CategoryId,
    string ItemCode,
    string Nomenclature,
    string? NomenclatureLocal,
    string? PartNumber,
    string TrackingModeCode,
    bool IsLotTracked,
    bool IsConsumable,
    bool RequiresCaseReturn,
    Guid UnitOfMeasureValueId,
    bool IsControlled,
    string? SerialPolicyCode = null);

/// <summary>Sets how an individually tracked model's serial numbers are treated (REQUIRED or OPTIONAL). A quantity-tracked model stays NONE.</summary>
public sealed record SetSerialPolicy(string SerialPolicyCode);

/// <summary>New lot; <see cref="ReceivingUnitId"/> lets a document maker of that unit register it while receiving.</summary>
public sealed record CreateLot(Guid ItemTypeId, string LotNumber, DateOnly? ManufactureDate, DateOnly? ExpiryDate, string? Remarks, Guid? ReceivingUnitId = null);

public sealed record SetAuthorization(
    Guid UnitId,
    Guid ItemTypeId,
    int AuthorizedQuantity,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    string? AuthorityReference,
    string? Remarks);

/// <summary>Holding filter; at least one of the two is set by the use cases.</summary>
public sealed record HoldingFilter(Guid? StoreId = null, Guid? OwnerUnitId = null);

/// <summary>One current-holdings row with its four facets kept separate.</summary>
public sealed record HoldingView(
    Guid HoldingId,
    Guid ItemTypeId,
    string ItemCode,
    string Nomenclature,
    string TrackingModeCode,
    Guid? SerializedItemId,
    string? SerialNumber,
    Guid? LotId,
    string? LotNumber,
    Guid OwnerUnitId,
    Guid StoreId,
    string PresenceCode,
    Guid? CustodianAppointmentId,
    Guid? CustodianPersonId,
    Guid? AssignedPersonId,
    Guid? AssignedTeamId,
    int Quantity,
    string? AssetId = null);

/// <summary>Stock position of one item type: quantities by presence relative to the store.</summary>
public sealed record StockPositionLine(
    Guid ItemTypeId,
    string ItemCode,
    string Nomenclature,
    string TrackingModeCode,
    int InStore,
    int OutOnDuty,
    int AwayForMaintenance,
    int IssuedToPeople = 0)
{
    /// <summary><see cref="InStore"/> counts only what is available: not given to a person or team, not out, not away.</summary>
    public int Total => InStore + OutOnDuty + AwayForMaintenance + IssuedToPeople;
}
