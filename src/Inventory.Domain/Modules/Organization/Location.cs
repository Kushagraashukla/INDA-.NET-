namespace Inventory.Domain.Modules.Organization;

/// <summary>
/// Physical site (table <c>org_location</c>, DATABASE_DESIGN T08).
/// Holds a free description only, never coordinates or operational data.
/// </summary>
public sealed class Location
{
    /// <summary>GUID v7 primary key.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Unique code, compared case-insensitively.</summary>
    public required string LocationCode { get; set; }

    public required string Name { get; set; }

    public string? Description { get; set; }

    public Guid? ResponsibleUnitId { get; set; }

    public Unit? ResponsibleUnit { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>Optimistic-concurrency token, incremented on every update.</summary>
    public long RowVersion { get; set; } = 1;
}
