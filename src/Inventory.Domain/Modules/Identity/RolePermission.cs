namespace Inventory.Domain.Modules.Identity;

/// <summary>Role ↔ permission junction (table <c>idn_role_permission</c>, DATABASE_DESIGN T20).</summary>
public sealed class RolePermission
{
    public Guid RoleId { get; set; }

    public Guid PermissionId { get; set; }
}
