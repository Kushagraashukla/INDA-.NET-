using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Audit;
using Inventory.Domain.Modules.Audit;
using Inventory.Domain.Modules.Identity;

namespace Inventory.Application.Modules.Identity;

public enum LoginOutcome
{
    Succeeded,

    /// <summary>Unknown user, wrong password or the System actor; deliberately indistinguishable.</summary>
    InvalidCredentials,
    LockedOut,
    Disabled,
}

/// <param name="Outcome">Result of the attempt.</param>
/// <param name="UserId">Set when the attempt succeeded.</param>
/// <param name="MustChangePassword">The user must change the password before doing anything else.</param>
/// <param name="LockedUntil">UTC end of the lockout when <see cref="LoginOutcome.LockedOut"/>.</param>
public sealed record LoginResult(LoginOutcome Outcome, Guid? UserId = null, bool MustChangePassword = false, DateTime? LockedUntil = null);

/// <summary>
/// Local sign-in with lockout (ADR-19; <c>LOCKOUT_THRESHOLD</c> / <c>LOCKOUT_MINUTES</c>) and
/// self-service password change. How the host keeps the signed-in state (cookie or token) is
/// decided with the API authentication mechanism (P4, OQ-26).
/// </summary>
public sealed class AuthenticationService(
    IIdentityData identity,
    IPasswordHasher hasher,
    IAdministrationReader administration,
    IClock clock,
    IUnitOfWork unitOfWork,
    ISecurityEventLog securityEvents)
{
    // Verified when the username is unknown, so the response time does not reveal whether it exists.
    internal const string DummyHash = "PBKDF2-SHA512$210000$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=";

    public async Task<LoginResult> LoginAsync(string username, string password, CancellationToken cancellationToken)
    {
        var typed = Truncate(username?.Trim());
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password) || password.Length > PasswordRules.MaximumLength)
        {
            return await FailAsync(null, typed, "invalid_input", new LoginResult(LoginOutcome.InvalidCredentials), cancellationToken).ConfigureAwait(false);
        }

        var user = await identity.FindUserByUsernameAsync(username.Trim(), cancellationToken).ConfigureAwait(false);
        if (user is null || user.IsSystem || user.PasswordHash is null)
        {
            hasher.Verify(DummyHash, password);
            return await FailAsync(null, typed, "invalid_credentials", new LoginResult(LoginOutcome.InvalidCredentials), cancellationToken).ConfigureAwait(false);
        }

        var now = clock.UtcNow;
        if (user.LockoutUntilAt is { } until && until > now)
        {
            return await FailAsync(user.Id, user.Username, "locked_out", new LoginResult(LoginOutcome.LockedOut, LockedUntil: until), cancellationToken).ConfigureAwait(false);
        }

        var check = hasher.Verify(user.PasswordHash, password);
        if (check == PasswordCheck.Failed)
        {
            await RecordFailureAsync(user, now, cancellationToken).ConfigureAwait(false);
            return user.LockoutUntilAt is { } lockedUntil && lockedUntil > now
                ? new LoginResult(LoginOutcome.LockedOut, LockedUntil: lockedUntil)
                : new LoginResult(LoginOutcome.InvalidCredentials);
        }

        if (user.StatusCode != UserStatuses.Active)
        {
            return await FailAsync(user.Id, user.Username, "disabled", new LoginResult(LoginOutcome.Disabled), cancellationToken).ConfigureAwait(false);
        }

        if (check == PasswordCheck.SuccessRehashNeeded)
        {
            user.PasswordHash = hasher.Hash(password);
        }

        user.FailedLoginCount = 0;
        user.LockoutUntilAt = null;
        user.LastLoginAt = now;
        securityEvents.Record(SecurityEventTypes.LoginSuccess, user.Id, user.Username);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new LoginResult(LoginOutcome.Succeeded, user.Id, user.MustChangePassword);
    }

    /// <summary>The signed-in user changes their own password; the current password is required.</summary>
    public async Task ChangePasswordAsync(Guid userId, string currentPassword, string newPassword, CancellationToken cancellationToken)
    {
        var user = Guard.Found(await identity.FindUserAsync(userId, cancellationToken).ConfigureAwait(false), "User", userId);
        Guard.Rule(!user.IsSystem && user.StatusCode == UserStatuses.Active && user.PasswordHash is not null,
            "idn.user.cannot_change_password", "The password of this account cannot be changed.");
        Guard.Rule(hasher.Verify(user.PasswordHash!, currentPassword ?? string.Empty) != PasswordCheck.Failed,
            "idn.password.current_wrong", "The current password is not correct.");
        PasswordRules.Validate(newPassword);
        Guard.Rule(!string.Equals(currentPassword, newPassword, StringComparison.Ordinal),
            "idn.password.unchanged", "The new password must differ from the current password.");

        user.PasswordHash = hasher.Hash(newPassword);
        user.MustChangePassword = false;
        user.PasswordChangedAt = clock.UtcNow;
        securityEvents.Record(SecurityEventTypes.PasswordChanged, user.Id, user.Username);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task RecordFailureAsync(User user, DateTime now, CancellationToken cancellationToken)
    {
        var threshold = await administration.GetIntegerAsync(SettingKeys.LockoutThreshold, SettingKeys.LockoutThresholdSeed, cancellationToken).ConfigureAwait(false);
        var minutes = await administration.GetIntegerAsync(SettingKeys.LockoutMinutes, SettingKeys.LockoutMinutesSeed, cancellationToken).ConfigureAwait(false);

        user.FailedLoginCount++;
        securityEvents.Record(SecurityEventTypes.LoginFailure, user.Id, user.Username, new { reason = "invalid_credentials" });
        if (threshold > 0 && user.FailedLoginCount >= threshold)
        {
            user.LockoutUntilAt = now.AddMinutes(minutes);
            user.FailedLoginCount = 0;
            securityEvents.Record(SecurityEventTypes.Lockout, user.Id, user.Username, new { until = user.LockoutUntilAt });
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<LoginResult> FailAsync(Guid? userId, string? username, string reason, LoginResult result, CancellationToken cancellationToken)
    {
        securityEvents.Record(SecurityEventTypes.LoginFailure, userId, username, new { reason });
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return result;
    }

    // The typed name is stored as entered (useful for spotting guessing), bounded in length.
    private static string? Truncate(string? text) => text is { Length: > 64 } ? text[..64] : text;
}
