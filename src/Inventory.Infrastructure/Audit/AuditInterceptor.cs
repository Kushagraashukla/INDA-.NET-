using System.Globalization;
using System.Text;
using System.Text.Json;
using Inventory.Application.Common.Abstractions;
using Inventory.Application.Modules.Audit;
using Inventory.Domain.Modules.Audit;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Reporting;
using Inventory.Domain.Modules.Transactions;
using Inventory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Inventory.Infrastructure.Audit;

/// <summary>Per-scope audit context: one correlation id groups every change of one use case (T57).</summary>
internal sealed class AuditContext
{
    public string CorrelationId { get; } = Guid.CreateVersion7().ToString();
}

/// <summary>
/// Writes one <c>aud_entry</c> per inserted, updated or deleted row in the same SaveChanges, hence the
/// same transaction (DATABASE_DESIGN §8.1). Changed columns only, as <c>{column: [before, after]}</c>.
/// Excluded (V-15): the ledger and the holdings projection, the audit tables themselves and the
/// append-only report register, which is its own record (who, when, watermarks, file hash).
/// Password hashes are never copied into the trail; only the fact that they changed.
/// </summary>
internal sealed class AuditInterceptor(ICurrentUser currentUser, AuditContext audit, IClock clock) : SaveChangesInterceptor
{
    private const string Anonymous = "(none)";
    private static readonly HashSet<Type> Excluded = [typeof(LedgerEntry), typeof(Holding), typeof(AuditEntry), typeof(SecurityEvent), typeof(GeneratedReport), typeof(GeneratedReportContent)];
    private (Guid? Id, string Name)? _actor;

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        if (eventData.Context is InventoryDbContext db)
        {
            AddEntries(db, ResolveActor(db));
        }

        return result;
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        if (eventData.Context is InventoryDbContext db)
        {
            var who = _actor is { } known && known.Id == currentUser.UserId ? known : await ResolveActorAsync(db, cancellationToken).ConfigureAwait(false);
            AddEntries(db, who);
        }

        return result;
    }

    private (Guid? Id, string Name) ResolveActor(InventoryDbContext db)
    {
        if (_actor is { } known && known.Id == currentUser.UserId)
        {
            return known;
        }

        var id = currentUser.UserId;
        var name = id is null ? Anonymous : db.Users.AsNoTracking().Where(u => u.Id == id).Select(u => u.Username).FirstOrDefault() ?? Anonymous;
        _actor = (id, name);
        return _actor.Value;
    }

    private async Task<(Guid? Id, string Name)> ResolveActorAsync(InventoryDbContext db, CancellationToken cancellationToken)
    {
        var id = currentUser.UserId;
        var name = id is null
            ? Anonymous
            : await db.Users.AsNoTracking().Where(u => u.Id == id).Select(u => u.Username).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false) ?? Anonymous;
        _actor = (id, name);
        return _actor.Value;
    }

    private void AddEntries(InventoryDbContext db, (Guid? Id, string Name) who)
    {
        db.ChangeTracker.DetectChanges();
        var now = clock.UtcNow;
        var changed = db.ChangeTracker.Entries()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted && !Excluded.Contains(e.Entity.GetType()))
            .ToList();
        foreach (var entry in changed)
        {
            var json = ChangesJson(entry);
            if (json is null)
            {
                continue;
            }

            db.AuditEntries.Add(new AuditEntry
            {
                OccurredAt = now,
                ActorUserId = who.Id,
                ActorUsername = who.Name,
                CorrelationId = audit.CorrelationId,
                ActionCode = entry.State switch
                {
                    EntityState.Added => AuditActions.Insert,
                    EntityState.Deleted => AuditActions.Delete,
                    _ => AuditActions.Update,
                },
                TableName = entry.Metadata.GetTableName() ?? entry.Metadata.Name,
                RecordId = string.Join('|', entry.Metadata.FindPrimaryKey()!.Properties.Select(p => Text(entry.Property(p.Name).CurrentValue))),
                ChangesJson = json,
            });
        }
    }

    private static string? ChangesJson(EntityEntry entry)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            var any = false;
            foreach (var property in entry.Properties)
            {
                var before = entry.State == EntityState.Added ? null : property.OriginalValue;
                var after = entry.State == EntityState.Deleted ? null : property.CurrentValue;
                if (entry.State == EntityState.Modified && (!property.IsModified || Equals(before, after)))
                {
                    continue;
                }

                any = true;
                writer.WritePropertyName(property.Metadata.GetColumnName());
                writer.WriteStartArray();
                var secret = entry.Entity is User && property.Metadata.Name == nameof(User.PasswordHash);
                WriteValue(writer, secret && before is not null ? "***" : Fingerprint(before));
                WriteValue(writer, secret && after is not null ? "***" : Fingerprint(after));
                writer.WriteEndArray();
            }

            writer.WriteEndObject();
            if (!any)
            {
                return null;
            }
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>Binary content (an image) is audited by size and hash, never copied into the trail.</summary>
    private static object? Fingerprint(object? value) =>
        value is byte[] bytes ? $"{bytes.Length} bytes, sha256 {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))}" : value;

    private static void WriteValue(Utf8JsonWriter writer, object? value)
    {
        switch (value)
        {
            case null:
                writer.WriteNullValue();
                break;
            case bool b:
                writer.WriteBooleanValue(b);
                break;
            case int or long or short:
                writer.WriteNumberValue(Convert.ToInt64(value, CultureInfo.InvariantCulture));
                break;
            default:
                writer.WriteStringValue(Text(value));
                break;
        }
    }

    // Same text forms as stored: upper-case GUIDs, ISO dates, fixed-width UTC timestamps.
    private static string Text(object? value) => value switch
    {
        null => string.Empty,
        Guid g => g.ToString().ToUpperInvariant(),
        DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        DateTime t => t.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };
}

/// <summary>Adds security events to the current unit of work (committed with its next save).</summary>
internal sealed class SecurityEventLog(InventoryDbContext db, AuditContext audit, IClock clock) : ISecurityEventLog
{
    public void Record(string eventTypeCode, Guid? userId, string? username, object? details = null) =>
        db.SecurityEvents.Add(new SecurityEvent
        {
            OccurredAt = clock.UtcNow,
            EventTypeCode = eventTypeCode,
            UserId = userId,
            Username = username,
            DetailsJson = details is null ? null : JsonSerializer.Serialize(details),
            CorrelationId = audit.CorrelationId,
        });
}
