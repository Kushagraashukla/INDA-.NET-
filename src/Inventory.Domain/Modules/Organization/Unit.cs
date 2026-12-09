namespace Inventory.Domain.Modules.Organization;

/// <summary>
/// Organizational unit in a single-parent tree (table <c>org_unit</c>, DATABASE_DESIGN T07).
/// <see cref="ParentUnitId"/> is null only for root units. Units are deactivated, never deleted.
/// </summary>
public sealed class Unit
{
    /// <summary>GUID v7 primary key.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid LevelTypeId { get; set; }

    public LevelType? LevelType { get; set; }

    public Guid? ParentUnitId { get; set; }

    public Unit? ParentUnit { get; set; }

    /// <summary>Unique code, compared case-insensitively.</summary>
    public required string UnitCode { get; set; }

    public required string Name { get; set; }

    public string? ShortName { get; set; }

    public string? NameLocal { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>Optimistic-concurrency token, incremented on every update.</summary>
    public long RowVersion { get; set; } = 1;
}
