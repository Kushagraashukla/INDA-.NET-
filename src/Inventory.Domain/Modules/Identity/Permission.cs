namespace Inventory.Domain.Modules.Identity;

/// <summary>
/// Entry of the fixed permission catalogue seeded by the application
/// (table <c>idn_permission</c>, DATABASE_DESIGN T19).
/// </summary>
public sealed class Permission
{
    /// <summary>GUID v7 primary key.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Unique code, e.g. <c>org.manage</c>.</summary>
    public required string PermissionCode { get; set; }

    /// <summary>One of <see cref="ModuleCodes"/>.</summary>
    public required string ModuleCode { get; set; }

    public required string Description { get; set; }
}
