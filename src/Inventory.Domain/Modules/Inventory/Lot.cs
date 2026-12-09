namespace Inventory.Domain.Modules.Inventory;

/// <summary>Lot/batch of a lot-tracked item type (table <c>inv_lot</c>, DATABASE_DESIGN T28).</summary>
public sealed class Lot
{
    /// <summary>GUID v7 primary key.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid ItemTypeId { get; set; }

    /// <summary>Unique per item type, case-insensitive.</summary>
    public required string LotNumber { get; set; }

    public DateOnly? ManufactureDate { get; set; }

    public DateOnly? ExpiryDate { get; set; }

    /// <summary>Administrative status only.</summary>
    public string LotStatusCode { get; set; } = LotStatuses.Active;

    public string? Remarks { get; set; }

    /// <summary>Optimistic-concurrency token, incremented on every update.</summary>
    public long RowVersion { get; set; } = 1;
}
