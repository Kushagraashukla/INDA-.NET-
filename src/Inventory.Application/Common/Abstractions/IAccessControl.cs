namespace Inventory.Application.Common.Abstractions;

/// <summary>
/// Authorization check performed by every use case (ADR-19): the current user must hold the
/// permission through a role granted for the organizational scope. Throws
/// <see cref="Errors.AccessDeniedException"/> when the check fails.
/// </summary>
public interface IAccessControl
{
    /// <summary>Permission must be granted for <paramref name="unitId"/> or an ancestor granted with sub-units.</summary>
    Task DemandAsync(string permissionCode, Guid unitId, CancellationToken cancellationToken);

    /// <summary>
    /// Permission must be granted installation-wide, i.e. at a top-level unit including sub-units.
    /// Used for configuration that is not tied to one unit (catalogue, roles, hierarchy levels).
    /// </summary>
    Task DemandInstallationWideAsync(string permissionCode, CancellationToken cancellationToken);

    /// <summary>
    /// The signed-in user, refused (like a permission check) when there is none or the account is
    /// disabled, locked out, the System actor or must change its password. Used to record makers and checkers.
    /// </summary>
    Task<Guid> GetActiveUserIdAsync(CancellationToken cancellationToken);

    /// <summary>The session's active profile grant, if any (see <see cref="ICurrentUser.ActiveUserRoleId"/>).</summary>
    Guid? ActiveUserRoleId => null;
}
