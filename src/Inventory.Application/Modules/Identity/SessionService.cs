using System.Security.Cryptography;
using System.Text;
using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Audit;
using Inventory.Domain.Modules.Audit;
using Inventory.Domain.Modules.Identity;

namespace Inventory.Application.Modules.Identity;

/// <summary>Server-side session; only a hash of the bearer secret is kept.</summary>
public sealed record SessionRecord(string TokenHash, Guid UserId, DateTime CreatedAt, DateTime LastActivityAt, Guid? ActiveUserRoleId = null);

/// <summary>The user of a live session and the grant selected as its active profile, if any.</summary>
public sealed record ResolvedSession(Guid UserId, Guid? ActiveUserRoleId);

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
    public async Task<Guid?> ResolveAsync(string? token, CancellationToken cancellationToken) =>
        (await ResolveSessionAsync(token, cancellationToken).ConfigureAwait(false))?.UserId;

    /// <summary>Like <see cref="ResolveAsync"/>, with the active profile; a profile whose grant is no longer valid is dropped.</summary>
    public async Task<ResolvedSession?> ResolveSessionAsync(string? token, CancellationToken cancellationToken)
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

        var activeUserRoleId = session.ActiveUserRoleId;
        if (activeUserRoleId is { } grantId)
        {
            var today = await administration.GetLocalTodayAsync(clock, cancellationToken).ConfigureAwait(false);
            if (await identity.FindValidGrantAsync(session.UserId, grantId, today, cancellationToken).ConfigureAwait(false) is null)
            {
                activeUserRoleId = null;
            }
        }

        store.Save(session with { LastActivityAt = now, ActiveUserRoleId = activeUserRoleId });
        return new ResolvedSession(session.UserId, activeUserRoleId);
    }

    /// <summary>
    /// Selects one of the signed-in user's own valid grants of a portal role as the active profile,
    /// or clears it (<paramref name="userRoleId"/> null). Never selects another user's grant; the
    /// switch is recorded as a security event. Permissions are re-evaluated on the next request.
    /// </summary>
    public async Task SwitchProfileAsync(string? token, Guid? userRoleId, CancellationToken cancellationToken)
    {
        var resolved = await ResolveSessionAsync(token, cancellationToken).ConfigureAwait(false)
            ?? throw new AccessDeniedException("session");
        var session = store.Find(Hash(token!))!;
        var user = await identity.FindUserAsync(resolved.UserId, cancellationToken).ConfigureAwait(false);
        if (user!.MustChangePassword)
        {
            throw new BusinessRuleException("idn.password.change_required", "The password must be changed before continuing.");
        }

        object details;
        if (userRoleId is { } grantId)
        {
            var today = await administration.GetLocalTodayAsync(clock, cancellationToken).ConfigureAwait(false);
            var found = await identity.FindValidGrantAsync(resolved.UserId, grantId, today, cancellationToken).ConfigureAwait(false)
                ?? throw new AccessDeniedException("idn.profile");
            Guard.Rule(found.Role.PortalCode is not null, "idn.profile.not_portal", "Only roles that belong to a portal can be selected as a profile.");
            details = new { from = resolved.ActiveUserRoleId, to = grantId, roleCode = found.Role.RoleCode, portal = found.Role.PortalCode, scopeUnitId = found.Grant.ScopeUnitId };
        }
        else
        {
            details = new { from = resolved.ActiveUserRoleId, to = (Guid?)null };
        }

        store.Save(session with { ActiveUserRoleId = userRoleId });
        securityEvents.Record(SecurityEventTypes.ProfileSwitched, resolved.UserId, user.Username, details);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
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
