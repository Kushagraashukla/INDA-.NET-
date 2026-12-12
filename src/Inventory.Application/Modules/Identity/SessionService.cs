using System.Security.Cryptography;
using System.Text;
using Inventory.Application.Common.Abstractions;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Audit;
using Inventory.Domain.Modules.Audit;
using Inventory.Domain.Modules.Identity;

namespace Inventory.Application.Modules.Identity;

/// <summary>Server-side session; only a hash of the bearer secret is kept.</summary>
public sealed record SessionRecord(string TokenHash, Guid UserId, DateTime CreatedAt, DateTime LastActivityAt);


/// <summary>Where sessions live (in memory for the single local process; sessions end when it restarts).</summary>
public interface ISessionStore
{
    SessionRecord? Find(string tokenHash);

    void Save(SessionRecord session);

    void Remove(string tokenHash);

    /// <summary>Ends every session (after a database restore).</summary>
    void Clear();
}

/// <param name="Login">Outcome of the credential check.</param>
/// <param name="Token">Opaque session secret, set only when the login succeeded. The host decides how it travels (cookie or header).</param>
public sealed record SessionStart(LoginResult Login, string? Token);

/// <summary>
/// Host-independent sign-in sessions (ADR-19): the API and a future desktop client both start a
/// session with <see cref="StartAsync"/> and resolve the current user with <see cref="ResolveAsync"/>.
/// A session ends after <c>SESSION_IDLE_TIMEOUT_MINUTES</c> without activity, on logout, or when the
/// account is no longer usable. Transport (cookie or token header) is a host setting, not decided here.
/// </summary>
public sealed class SessionService(
    AuthenticationService authentication,
    ISessionStore store,
    IIdentityData identity,
    IAdministrationReader administration,
    ISecurityEventLog securityEvents,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    public async Task<SessionStart> StartAsync(string username, string password, CancellationToken cancellationToken)
    {
        var login = await authentication.LoginAsync(username, password, cancellationToken).ConfigureAwait(false);
        if (login.Outcome != LoginOutcome.Succeeded)
        {
            return new SessionStart(login, null);
        }

        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var now = clock.UtcNow;
        store.Save(new SessionRecord(Hash(token), login.UserId!.Value, now, now));
        return new SessionStart(login, token);
    }

    /// <summary>The user of a live session, refreshing its idle timer; null when unknown, idle too long or the account is unusable.</summary>
    public async Task<Guid?> ResolveAsync(string? token, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(token) || store.Find(Hash(token)) is not { } session)
        {
            return null;
        }

        var now = clock.UtcNow;
        var idleMinutes = await administration.GetIntegerAsync(SettingKeys.SessionIdleTimeoutMinutes, SettingKeys.SessionIdleTimeoutMinutesSeed, cancellationToken)
            .ConfigureAwait(false);
        var user = await identity.FindUserAsync(session.UserId, cancellationToken).ConfigureAwait(false);
        var usable = user is { IsSystem: false, StatusCode: UserStatuses.Active } && (user.LockoutUntilAt is null || user.LockoutUntilAt <= now);
        if (!usable || now - session.LastActivityAt > TimeSpan.FromMinutes(idleMinutes))
        {
            store.Remove(session.TokenHash);
            return null;
        }

        store.Save(session with { LastActivityAt = now });
        return session.UserId;
    }

    public async Task EndAsync(string? token, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(token) || store.Find(Hash(token)) is not { } session)
        {
            return;
        }

        store.Remove(session.TokenHash);
        securityEvents.Record(SecurityEventTypes.Logout, session.UserId, null);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
