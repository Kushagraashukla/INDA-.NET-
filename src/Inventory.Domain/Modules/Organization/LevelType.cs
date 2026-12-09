namespace Inventory.Domain.Modules.Organization;

/// <summary>
/// Configurable hierarchy level such as Battalion or Company (table <c>org_level_type</c>,
/// DATABASE_DESIGN T05). Levels are deactivated, never deleted.
/// </summary>
public sealed class LevelType
{
    /// <summary>GUID v7 primary key.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Stable unique code, e.g. <c>BATTALION</c>.</summary>
    public required string LevelCode { get; set; }

    public required string Name { get; set; }

    public string? NameLocal { get; set; }

    /// <summary>Display/sort order only; 1 = highest. Must be greater than zero.</summary>
    public int RankOrder { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>Optimistic-concurrency token, incremented on every update.</summary>
    public long RowVersion { get; set; } = 1;
}
