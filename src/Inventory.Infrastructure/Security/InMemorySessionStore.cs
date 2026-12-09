using System.Collections.Concurrent;
using Inventory.Application.Modules.Identity;

namespace Inventory.Infrastructure.Security;

/// <summary>
/// Session store for the single local process (ADR-13). Sessions are not persisted: a restart signs
/// everyone out, which is acceptable for an offline single-computer installation.
/// </summary>
internal sealed class InMemorySessionStore : ISessionStore
{
    private readonly ConcurrentDictionary<string, SessionRecord> _sessions = new(StringComparer.Ordinal);

    public SessionRecord? Find(string tokenHash) => _sessions.TryGetValue(tokenHash, out var session) ? session : null;

    public void Save(SessionRecord session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _sessions[session.TokenHash] = session;
    }

    public void Remove(string tokenHash) => _sessions.TryRemove(tokenHash, out _);

    public void Clear() => _sessions.Clear();
}
