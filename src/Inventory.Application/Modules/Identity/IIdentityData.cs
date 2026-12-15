using Inventory.Domain.Modules.Identity;

namespace Inventory.Application.Modules.Identity;

/// <summary>A role grant's organizational scope (<c>idn_user_role</c>).</summary>
public sealed record GrantScope(Guid ScopeUnitId, bool IncludeSubunits);

/// <summary>Persistence port of the Identity module. <c>Find…</c> methods return tracked entities.</summary>
public interface IIdentityData
{
    Task<User?> FindUserAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Case-insensitive lookup by username.</summary>
    Task<User?> FindUserByUsernameAsync(string username, CancellationToken cancellationToken);

    Task<bool> UsernameExistsAsync(string username, CancellationToken cancellationToken);

    Task<bool> PersonHasUserAsync(Guid personId, CancellationToken cancellationToken);

    Task<Role?> FindRoleAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> RoleCodeExistsAsync(string roleCode, CancellationToken cancellationToken);

    Task<Permission?> FindPermissionAsync(string permissionCode, CancellationToken cancellationToken);

    Task<IReadOnlyList<string>> GetPermissionCodesAsync(CancellationToken cancellationToken);

    Task<RolePermission?> FindRolePermissionAsync(Guid roleId, Guid permissionId, CancellationToken cancellationToken);

    Task<UserRole?> FindUserRoleAsync(Guid id, CancellationToken cancellationToken);

    Task<User?> FindUserByPersonAsync(Guid personId, CancellationToken cancellationToken);

    /// <summary>The grants of the role to the user for the unit that are valid on the date.</summary>
    Task<IReadOnlyList<UserRole>> GetValidGrantsAsync(Guid userId, Guid roleId, Guid scopeUnitId, DateOnly date, CancellationToken cancellationToken);

    /// <summary>
    /// Scopes in which <paramref name="userId"/> holds <paramref name="permissionCode"/> on
    /// <paramref name="date"/> through an active role. All of the user's own valid grants count.
    /// </summary>
    Task<IReadOnlyList<GrantScope>> GetGrantScopesAsync(Guid userId, string permissionCode, DateOnly date, CancellationToken cancellationToken);

    void Add(object entity);

    void Remove(object entity);
}
