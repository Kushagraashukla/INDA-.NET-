using Inventory.Domain.Modules.Receipts;

namespace Inventory.Application.Modules.Receipts;

/// <summary>Persistence port of the weapon-registration workflow. <c>Find…</c> and <c>Lines</c> return tracked entities.</summary>
public interface IWeaponRegistrationData
{
    Task<WeaponRegistration?> FindAsync(Guid id, CancellationToken cancellationToken);

    Task<WeaponRegistration?> FindBySubmissionKeyAsync(Guid userId, string key, CancellationToken cancellationToken);

    Task<IReadOnlyList<WeaponRegistrationLine>> LinesAsync(Guid registrationId, CancellationToken cancellationToken);

    Task<IReadOnlyList<WeaponRegistrationEvent>> EventsAsync(Guid registrationId, CancellationToken cancellationToken);

    /// <summary>Registrations of the working unit, newest first.</summary>
    Task<IReadOnlyList<WeaponRegistration>> ListAsync(Guid unitId, CancellationToken cancellationToken);

    /// <summary>Every registration that is not yet closed (pending, returned or approved), for the work lists.</summary>
    Task<IReadOnlyList<WeaponRegistration>> OpenAsync(CancellationToken cancellationToken);

    /// <summary>Serial numbers per registration, for the list summary: (registration id, item type id) pairs with counts.</summary>
    Task<IReadOnlyList<(Guid RegistrationId, Guid ItemTypeId, int Count)>> LineSummaryAsync(IReadOnlyCollection<Guid> registrationIds, CancellationToken cancellationToken);

    /// <summary>Whether the serial is on another registration that is still open (pending, returned or approved).</summary>
    Task<bool> SerialOnOpenRegistrationAsync(Guid itemTypeId, string serialNumber, Guid exceptRegistrationId, CancellationToken cancellationToken);

    Task<string?> RoleNamesOfUserAsync(Guid userId, CancellationToken cancellationToken);

    Task<string?> DocumentNumberAsync(Guid documentId, CancellationToken cancellationToken);

    Task<string> UserDisplayNameAsync(Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Domain.Modules.Organization.Unit>> UnitsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<Domain.Modules.Organization.Store>> ActiveStoresAsync(CancellationToken cancellationToken);

    void Add(object entity);

    void Remove(object entity);
}
