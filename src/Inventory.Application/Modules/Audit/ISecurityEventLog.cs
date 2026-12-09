namespace Inventory.Application.Modules.Audit;

/// <summary>
/// Records security events (table <c>aud_security_event</c>, §8.1). The event is written with the
/// next save of the current unit of work, so it commits or rolls back with the change it describes.
/// </summary>
public interface ISecurityEventLog
{
    /// <param name="eventTypeCode">One of <see cref="Domain.Modules.Audit.SecurityEventTypes"/>.</param>
    /// <param name="details">Optional object serialized to <c>details_json</c>; never put secrets in it.</param>
    void Record(string eventTypeCode, Guid? userId, string? username, object? details = null);
}
