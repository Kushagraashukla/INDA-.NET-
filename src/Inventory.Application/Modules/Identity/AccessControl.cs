using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Organization;
using Inventory.Domain.Modules.Identity;

namespace Inventory.Application.Modules.Identity;

/// <summary>
/// Permission + organizational-scope check (ADR-19). A grant on a unit covers that unit, and its
/// sub-units when <c>include_subunits</c> is set. Disabled, locked-out and System accounts, and
/// accounts that must change their password first, are refused.
/// </summary>
public sealed class AccessControl(
    ICurrentUser currentUser,
    IIdentityData identity,
    IOrganizationData organization,
    IAdministrationReader administration,
    IClock clock) : IAccessControl
{
    public async Task DemandAsync(string permissionCode, Guid unitId, CancellationToken cancellationToken)
    {
        var scopes = await GetScopesAsync(permissionCode, cancellationToken).ConfigureAwait(false);
        if (scopes.Any(s => s.ScopeUnitId == unitId))
        {
            return;
        }

        var inherited = scopes.Where(s => s.IncludeSubunits).Select(s => s.ScopeUnitId).ToHashSet();
        if (inherited.Count > 0)
        {
            var ancestors = await organization.GetAncestorIdsAsync(unitId, cancellationToken).ConfigureAwait(false);
            if (ancestors.Any(inherited.Contains))
            {
                return;
            }
        }

        throw new AccessDeniedException(permissionCode);
    }

    public async Task DemandAnywhereAsync(string permissionCode, CancellationToken cancellationToken)
    {
        var scopes = await GetScopesAsync(permissionCode, cancellationToken).ConfigureAwait(false);
        if (scopes.Count == 0)
        {
            throw new AccessDeniedException(permissionCode);
        }
    }

    public async Task DemandInstallationWideAsync(string permissionCode, CancellationToken cancellationToken)
    {
        var scopes = await GetScopesAsync(permissionCode, cancellationToken).ConfigureAwait(false);
        foreach (var scope in scopes.Where(s => s.IncludeSubunits))
        {
            var ancestors = await organization.GetAncestorIdsAsync(scope.ScopeUnitId, cancellationToken).ConfigureAwait(false);
            if (ancestors.Count == 0)
            {
                return;
            }
        }

        throw new AccessDeniedException(permissionCode);
    }

    public Task<Guid> GetActiveUserIdAsync(CancellationToken cancellationToken) => ActiveUserIdAsync("session", cancellationToken);

    private async Task<IReadOnlyList<GrantScope>> GetScopesAsync(string permissionCode, CancellationToken cancellationToken)
    {
        var userId = await ActiveUserIdAsync(permissionCode, cancellationToken).ConfigureAwait(false);
        var today = await administration.GetLocalTodayAsync(clock, cancellationToken).ConfigureAwait(false);
        return await identity.GetGrantScopesAsync(userId, permissionCode, today, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Guid> ActiveUserIdAsync(string permissionCode, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            throw new AccessDeniedException(permissionCode);
        }

        var user = await identity.FindUserAsync(userId, cancellationToken).ConfigureAwait(false);
        if (user is null || user.IsSystem || user.StatusCode != UserStatuses.Active
            || (user.LockoutUntilAt is { } until && until > clock.UtcNow))
        {
            throw new AccessDeniedException(permissionCode);
        }

        if (user.MustChangePassword)
        {
            throw new BusinessRuleException("idn.password.change_required", "The password must be changed before continuing.");
        }

        return userId;
    }
}
