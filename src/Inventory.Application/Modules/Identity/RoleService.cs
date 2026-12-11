using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Audit;
using Inventory.Application.Modules.Organization;
using Inventory.Domain.Modules.Audit;
using Inventory.Domain.Modules.Identity;

namespace Inventory.Application.Modules.Identity;

/// <summary>
/// Roles, their permissions and dated, scoped role grants. Grants are ended, never deleted,
/// so "who had authority on date D" stays answerable (T21).
/// </summary>
public sealed class RoleService(
    IIdentityData identity,
    IOrganizationData organization,
    IAccessControl access,
    IUnitOfWork unitOfWork,
    ISecurityEventLog securityEvents)
{
    public async Task<Guid> CreateRoleAsync(CreateRole command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await access.DemandInstallationWideAsync(PermissionCatalog.RoleManage, cancellationToken).ConfigureAwait(false);

        var code = Guard.Required(command.RoleCode, "Role code");
        Guard.Rule(!await identity.RoleCodeExistsAsync(code, cancellationToken).ConfigureAwait(false),
            "idn.role.duplicate_code", $"Role code '{code}' is already used.");

        var portal = Guard.Optional(command.PortalCode)?.ToUpperInvariant();
        Guard.Rule(portal is null || PortalCodes.All.Contains(portal), "idn.role.portal", "Unknown portal.");
        var role = new Role { RoleCode = code, Name = Guard.Required(command.Name, "Name"), Description = Guard.Optional(command.Description), PortalCode = portal };
        identity.Add(role);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return role.Id;
    }

    public async Task GrantPermissionAsync(Guid roleId, string permissionCode, CancellationToken cancellationToken)
    {
        await access.DemandInstallationWideAsync(PermissionCatalog.RoleManage, cancellationToken).ConfigureAwait(false);
        Guard.Found(await identity.FindRoleAsync(roleId, cancellationToken).ConfigureAwait(false), "Role", roleId);
        var permission = await identity.FindPermissionAsync(permissionCode, cancellationToken).ConfigureAwait(false)
            ?? throw new BusinessRuleException("idn.permission.unknown", $"Unknown permission '{permissionCode}'.");

        if (await identity.FindRolePermissionAsync(roleId, permission.Id, cancellationToken).ConfigureAwait(false) is null)
        {
            identity.Add(new RolePermission { RoleId = roleId, PermissionId = permission.Id });
            securityEvents.Record(SecurityEventTypes.RoleGrantChanged, null, null, new { change = "permission_granted", roleId, permissionCode });
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task RevokePermissionAsync(Guid roleId, string permissionCode, CancellationToken cancellationToken)
    {
        await access.DemandInstallationWideAsync(PermissionCatalog.RoleManage, cancellationToken).ConfigureAwait(false);
        var permission = await identity.FindPermissionAsync(permissionCode, cancellationToken).ConfigureAwait(false);
        if (permission is not null
            && await identity.FindRolePermissionAsync(roleId, permission.Id, cancellationToken).ConfigureAwait(false) is { } link)
        {
            identity.Remove(link);
            securityEvents.Record(SecurityEventTypes.RoleGrantChanged, null, null, new { change = "permission_revoked", roleId, permissionCode });
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Grants a role to a user for a unit (and optionally its sub-units) over a period.</summary>
    public async Task<Guid> GrantRoleAsync(GrantRole command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await access.DemandAsync(PermissionCatalog.RoleManage, command.ScopeUnitId, cancellationToken).ConfigureAwait(false);

        var user = Guard.Found(await identity.FindUserAsync(command.UserId, cancellationToken).ConfigureAwait(false), "User", command.UserId);
        Guard.Rule(!user.IsSystem, "idn.user.system", "Roles cannot be granted to the System account.");
        var role = Guard.Found(await identity.FindRoleAsync(command.RoleId, cancellationToken).ConfigureAwait(false), "Role", command.RoleId);
        Guard.Rule(role.IsActive, "idn.role.inactive", $"Role '{role.RoleCode}' is not active.");
        var unit = Guard.Found(await organization.FindUnitAsync(command.ScopeUnitId, cancellationToken).ConfigureAwait(false), "Unit", command.ScopeUnitId);
        Guard.Rule(unit.IsActive, "org.unit.inactive", $"Unit '{unit.UnitCode}' is not active.");
        Guard.Period(command.ValidFrom, command.ValidTo, "Role grant");

        var grant = new UserRole
        {
            UserId = command.UserId,
            RoleId = command.RoleId,
            ScopeUnitId = command.ScopeUnitId,
            IncludeSubunits = command.IncludeSubunits,
            ValidFrom = command.ValidFrom,
            ValidTo = command.ValidTo,
        };
        identity.Add(grant);
        securityEvents.Record(SecurityEventTypes.RoleGrantChanged, user.Id, user.Username,
            new { change = "role_granted", grantId = grant.Id, role.RoleCode, command.ScopeUnitId, command.ValidFrom, command.ValidTo });
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return grant.Id;
    }

    public async Task EndRoleGrantAsync(Guid userRoleId, DateOnly validTo, CancellationToken cancellationToken)
    {
        var grant = Guard.Found(await identity.FindUserRoleAsync(userRoleId, cancellationToken).ConfigureAwait(false), "Role grant", userRoleId);
        await access.DemandAsync(PermissionCatalog.RoleManage, grant.ScopeUnitId, cancellationToken).ConfigureAwait(false);
        Guard.Period(grant.ValidFrom, validTo, "Role grant");
        Guard.Rule(grant.ValidTo is null || validTo <= grant.ValidTo, "idn.grant.extend", "Use a new grant to extend a role grant.");

        grant.ValidTo = validTo;
        securityEvents.Record(SecurityEventTypes.RoleGrantChanged, grant.UserId, null, new { change = "role_grant_ended", grantId = grant.Id, validTo });
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
