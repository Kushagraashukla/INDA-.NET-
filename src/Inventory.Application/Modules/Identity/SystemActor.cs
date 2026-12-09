using Inventory.Application.Common.Abstractions;
using Inventory.Domain.Modules.Identity;

namespace Inventory.Application.Modules.Identity;

/// <summary>
/// The System actor (DATABASE_DESIGN T17, <c>is_system = 1</c>) that posts approved documents and
/// performs scheduled work. It can never sign in: it is disabled and has no usable password.
/// Created on first use if the installation has not seeded it yet.
/// </summary>
public sealed class SystemActor(IIdentityData identity, IClock clock)
{
    public async Task<Guid> GetUserIdAsync(CancellationToken cancellationToken)
    {
        var user = await identity.FindUserByUsernameAsync(User.SystemUsername, cancellationToken).ConfigureAwait(false);
        if (user is not null)
        {
            return user.Id;
        }

        user = new User
        {
            Username = User.SystemUsername,
            DisplayName = "System",
            IsSystem = true,
            StatusCode = UserStatuses.Disabled,
            MustChangePassword = false,
            CreatedAt = clock.UtcNow,
        };
        identity.Add(user);
        return user.Id;
    }
}
