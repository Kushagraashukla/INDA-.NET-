using Inventory.Application.Modules.Identity;
using Inventory.Domain.Modules.Identity;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence.DataAccess;

internal sealed class IdentityData(InventoryDbContext db) : IIdentityData
{
    public Task<User?> FindUserAsync(Guid id, CancellationToken cancellationToken) =>
        db.Users.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    // username has COLLATE NOCASE, so '=' compares case-insensitively in SQLite.
    public Task<User?> FindUserByUsernameAsync(string username, CancellationToken cancellationToken) =>
        db.Users.FirstOrDefaultAsync(e => e.Username == username, cancellationToken);

    public Task<bool> UsernameExistsAsync(string username, CancellationToken cancellationToken) =>
        db.Users.AnyAsync(e => e.Username == username, cancellationToken);

    public Task<User?> FindUserByPersonAsync(Guid personId, CancellationToken cancellationToken) =>
        db.Users.FirstOrDefaultAsync(e => e.PersonId == personId && !e.IsSystem, cancellationToken);

    public async Task<IReadOnlyList<UserRole>> GetValidGrantsAsync(Guid userId, Guid roleId, Guid scopeUnitId, DateOnly date, CancellationToken cancellationToken) =>
        await db.UserRoles.Where(e => e.UserId == userId && e.RoleId == roleId && e.ScopeUnitId == scopeUnitId && e.ValidFrom <= date && (e.ValidTo == null || e.ValidTo >= date))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<bool> PersonHasUserAsync(Guid personId, CancellationToken cancellationToken) =>
        db.Users.AnyAsync(e => e.PersonId == personId, cancellationToken);

    public Task<Role?> FindRoleAsync(Guid id, CancellationToken cancellationToken) =>
        db.Roles.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<bool> RoleCodeExistsAsync(string roleCode, CancellationToken cancellationToken) =>
        db.Roles.AnyAsync(e => e.RoleCode == roleCode, cancellationToken);

    public Task<Permission?> FindPermissionAsync(string permissionCode, CancellationToken cancellationToken) =>
        db.Permissions.FirstOrDefaultAsync(e => e.PermissionCode == permissionCode, cancellationToken);

    public async Task<IReadOnlyList<string>> GetPermissionCodesAsync(CancellationToken cancellationToken) =>
        await db.Permissions.AsNoTracking().Select(p => p.PermissionCode).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<RolePermission?> FindRolePermissionAsync(Guid roleId, Guid permissionId, CancellationToken cancellationToken) =>
        db.RolePermissions.FirstOrDefaultAsync(e => e.RoleId == roleId && e.PermissionId == permissionId, cancellationToken);

    public Task<UserRole?> FindUserRoleAsync(Guid id, CancellationToken cancellationToken) =>
        db.UserRoles.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public async Task<IReadOnlyList<GrantScope>> GetGrantScopesAsync(Guid userId, string permissionCode, DateOnly date, CancellationToken cancellationToken) =>
        await (
            from grant in db.UserRoles.AsNoTracking()
            join role in db.Roles on grant.RoleId equals role.Id
            join link in db.RolePermissions on role.Id equals link.RoleId
            join permission in db.Permissions on link.PermissionId equals permission.Id
            where grant.UserId == userId
                  && role.IsActive
                  && permission.PermissionCode == permissionCode
                  && grant.ValidFrom <= date
                  && (grant.ValidTo == null || grant.ValidTo >= date)
            select new GrantScope(grant.ScopeUnitId, grant.IncludeSubunits))
            .Distinct()
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(object entity) => db.Add(entity);

    public void Remove(object entity) => db.Remove(entity);
}
