using Inventory.Domain.Modules.Organization;

namespace Inventory.Application.Modules.Organization;

/// <summary>Persistence port of the Organization module. <c>Find…</c> methods return tracked entities.</summary>
public interface IOrganizationData
{
    Task<LevelType?> FindLevelTypeAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> LevelCodeExistsAsync(string levelCode, CancellationToken cancellationToken);

    Task<bool> LevelRuleExistsAsync(Guid parentLevelTypeId, Guid childLevelTypeId, CancellationToken cancellationToken);

    Task<Unit?> FindUnitAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> UnitCodeExistsAsync(string unitCode, CancellationToken cancellationToken);

    /// <summary>Ancestors of <paramref name="unitId"/>, parent first; empty for a top-level unit.</summary>
    Task<IReadOnlyList<Guid>> GetAncestorIdsAsync(Guid unitId, CancellationToken cancellationToken);

    /// <summary>Level types of the direct children of <paramref name="unitId"/>.</summary>
    Task<IReadOnlyList<Guid>> GetChildLevelTypeIdsAsync(Guid unitId, CancellationToken cancellationToken);

    Task<Location?> FindLocationAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> LocationCodeExistsAsync(string locationCode, CancellationToken cancellationToken);

    Task<Store?> FindStoreAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> StoreCodeExistsAsync(string storeCode, CancellationToken cancellationToken);

    Task<Appointment?> FindAppointmentAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> AppointmentCodeExistsAsync(Guid unitId, string appointmentCode, CancellationToken cancellationToken);

    void Add(object entity);
}
