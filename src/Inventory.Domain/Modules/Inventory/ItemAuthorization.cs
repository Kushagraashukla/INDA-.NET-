namespace Inventory.Domain.Modules.Inventory;

/// <summary>
/// Authorized holding (entitlement) of an item type for a unit over a period
/// (table <c>inv_authorization</c>, DATABASE_DESIGN T29). Never mixed with actual holdings;
/// periods for the same unit and item type may not overlap.
/// </summary>
public sealed class ItemAuthorization
{
    /// <summary>GUID v7 primary key.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid UnitId { get; set; }

    public Guid ItemTypeId { get; set; }

    public int AuthorizedQuantity { get; set; }

    public DateOnly EffectiveFrom { get; set; }

    public DateOnly? EffectiveTo { get; set; }

    /// <summary>Letter/order reference.</summary>
    public string? AuthorityReference { get; set; }

    public string? Remarks { get; set; }

    /// <summary>Optimistic-concurrency token, incremented on every update.</summary>
    public long RowVersion { get; set; } = 1;

    /// <summary>Whether the two periods share at least one day.</summary>
    public bool Overlaps(DateOnly from, DateOnly? to) =>
        EffectiveFrom <= (to ?? DateOnly.MaxValue) && from <= (EffectiveTo ?? DateOnly.MaxValue);
}
