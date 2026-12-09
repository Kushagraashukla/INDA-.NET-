namespace Inventory.Domain.Modules.Personnel;

/// <summary>Named team within a unit (table <c>per_team</c>, DATABASE_DESIGN T13).</summary>
public sealed class Team
{
    /// <summary>GUID v7 primary key.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid UnitId { get; set; }

    /// <summary>Code unique within the unit.</summary>
    public required string TeamCode { get; set; }

    public required string Name { get; set; }

    /// <summary>Default accountable person for team assignments.</summary>
    public Guid? LeaderPersonId { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>Optimistic-concurrency token, incremented on every update.</summary>
    public long RowVersion { get; set; } = 1;
}
