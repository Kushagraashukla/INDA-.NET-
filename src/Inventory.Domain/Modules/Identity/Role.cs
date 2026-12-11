namespace Inventory.Domain.Modules.Identity;

/// <summary>Role: a named set of permissions (table <c>idn_role</c>, DATABASE_DESIGN T18).</summary>
public sealed class Role
{
    /// <summary>GUID v7 primary key.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string RoleCode { get; set; }

    public required string Name { get; set; }

    public string? Description { get; set; }

    /// <summary>Seeded administrator role.</summary>
    public bool IsSystem { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>Portal of a profile role (<see cref="PortalCodes"/>); null for a general role.</summary>
    public string? PortalCode { get; set; }

    /// <summary>Optimistic-concurrency token, incremented on every update.</summary>
    public long RowVersion { get; set; } = 1;
}
