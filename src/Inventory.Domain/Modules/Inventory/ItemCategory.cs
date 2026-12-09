namespace Inventory.Domain.Modules.Inventory;

/// <summary>Node of the configurable category tree (table <c>inv_item_category</c>, DATABASE_DESIGN T24).</summary>
public sealed class ItemCategory
{
    /// <summary>GUID v7 primary key.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Null for top-level categories.</summary>
    public Guid? ParentCategoryId { get; set; }

    public required string CategoryCode { get; set; }

    public required string Name { get; set; }

    public string? NameLocal { get; set; }

    public int SortOrder { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>Optimistic-concurrency token, incremented on every update.</summary>
    public long RowVersion { get; set; } = 1;
}
