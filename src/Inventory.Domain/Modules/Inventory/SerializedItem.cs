namespace Inventory.Domain.Modules.Inventory;

/// <summary>
/// Serialized item register (table <c>inv_serialized_item</c>, DATABASE_DESIGN T26).
/// The serial number changes only by posting an identifier-correction document (PD-15).
/// </summary>
public sealed class SerializedItem
{
    /// <summary>GUID v7 primary key.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Must reference a <see cref="TrackingModes.Serialized"/> item type.</summary>
    public Guid ItemTypeId { get; set; }

    /// <summary>Primary identifier as marked on the item; unique per item type, case-insensitive.</summary>
    public required string SerialNumber { get; set; }

    public string ChargeStatusCode { get; set; } = ChargeStatuses.Pending;

    public string ServiceabilityCode { get; set; } = Serviceabilities.Serviceable;

    public string? Remarks { get; set; }

    /// <summary>Optimistic-concurrency token, incremented on every update.</summary>
    public long RowVersion { get; set; } = 1;
}
