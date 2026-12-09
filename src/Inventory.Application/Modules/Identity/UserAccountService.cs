using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Personnel;
using Inventory.Domain.Modules.Identity;

namespace Inventory.Application.Modules.Identity;

/// <summary>
/// Administration of user accounts. New and reset passwords are temporary: the user must
/// change them at the next sign-in. The System actor cannot be modified.
/// </summary>
public sealed class UserAccountService(
    IIdentityData identity,
    IPersonnelData personnel,
    IPasswordHasher hasher,
    IAccessControl access,
    IClock clock,
    IUnitOfWork unitOfWork)
{
    public async Task<Guid> CreateUserAsync(CreateUser command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await access.DemandInstallationWideAsync(PermissionCatalog.UserManage, cancellationToken).ConfigureAwait(false);

        var username = Guard.Required(command.Username, "Username");
        Guard.Rule(!string.Equals(username, User.SystemUsername, StringComparison.OrdinalIgnoreCase),
            "idn.user.reserved", $"The username '{username}' is reserved.");
        Guard.Rule(!await identity.UsernameExistsAsync(username, cancellationToken).ConfigureAwait(false),
            "idn.user.duplicate_username", $"The username '{username}' is already used.");
        PasswordRules.Validate(command.InitialPassword);
        if (command.PersonId is { } personId)
        {
            Guard.Found(await personnel.FindPersonAsync(personId, cancellationToken).ConfigureAwait(false), "Person", personId);
            Guard.Rule(!await identity.PersonHasUserAsync(personId, cancellationToken).ConfigureAwait(false),
                "idn.user.person_linked", "This person already has a user account.");
        }

        var user = new User
        {
            Username = username,
            DisplayName = Guard.Required(command.DisplayName, "Display name"),
            PasswordHash = hasher.Hash(command.InitialPassword),
            PersonId = command.PersonId,
            MustChangePassword = true,
            CreatedAt = clock.UtcNow,
        };
        identity.Add(user);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return user.Id;
    }

    /// <summary>Sets a temporary password and lifts any lockout.</summary>
    public async Task ResetPasswordAsync(Guid userId, string temporaryPassword, CancellationToken cancellationToken)
    {
        await access.DemandInstallationWideAsync(PermissionCatalog.UserManage, cancellationToken).ConfigureAwait(false);
        var user = await FindModifiableUserAsync(userId, cancellationToken).ConfigureAwait(false);
        PasswordRules.Validate(temporaryPassword);

        user.PasswordHash = hasher.Hash(temporaryPassword);
        user.MustChangePassword = true;
        user.FailedLoginCount = 0;
        user.LockoutUntilAt = null;
        user.PasswordChangedAt = clock.UtcNow;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task SetStatusAsync(Guid userId, string statusCode, CancellationToken cancellationToken)
    {
        await access.DemandInstallationWideAsync(PermissionCatalog.UserManage, cancellationToken).ConfigureAwait(false);
        var user = await FindModifiableUserAsync(userId, cancellationToken).ConfigureAwait(false);
        Guard.Rule(UserStatuses.All.Contains(statusCode), "idn.user.status", $"Unknown status '{statusCode}'.");

        user.StatusCode = statusCode;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<User> FindModifiableUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = Guard.Found(await identity.FindUserAsync(userId, cancellationToken).ConfigureAwait(false), "User", userId);
        Guard.Rule(!user.IsSystem, "idn.user.system", "The System account cannot be modified.");
        return user;
    }
}
