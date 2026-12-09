using Inventory.Application.Modules.Organization;
using Inventory.Domain.Modules.Organization;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence.DataAccess;

internal sealed class OrganizationData(InventoryDbContext db) : IOrganizationData
{
    public Task<LevelType?> FindLevelTypeAsync(Guid id, CancellationToken cancellationToken) =>
        db.LevelTypes.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<bool> LevelCodeExistsAsync(string levelCode, CancellationToken cancellationToken) =>
        db.LevelTypes.AnyAsync(e => e.LevelCode == levelCode, cancellationToken);

    public Task<bool> LevelRuleExistsAsync(Guid parentLevelTypeId, Guid childLevelTypeId, CancellationToken cancellationToken) =>
        db.LevelRules.AnyAsync(r => r.ParentLevelTypeId == parentLevelTypeId && r.ChildLevelTypeId == childLevelTypeId, cancellationToken);

    public Task<Unit?> FindUnitAsync(Guid id, CancellationToken cancellationToken) =>
        db.Units.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<bool> UnitCodeExistsAsync(string unitCode, CancellationToken cancellationToken) =>
        db.Units.AnyAsync(e => e.UnitCode == unitCode, cancellationToken);

    public Task<IReadOnlyList<Guid>> GetAncestorIdsAsync(Guid unitId, CancellationToken cancellationToken) =>
        HierarchyQueries.UnitAncestorsAsync(db, unitId, cancellationToken);

    public async Task<IReadOnlyList<Guid>> GetChildLevelTypeIdsAsync(Guid unitId, CancellationToken cancellationToken) =>
        await db.Units.AsNoTracking().Where(u => u.ParentUnitId == unitId).Select(u => u.LevelTypeId).Distinct()
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<Location?> FindLocationAsync(Guid id, CancellationToken cancellationToken) =>
        db.Locations.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<bool> LocationCodeExistsAsync(string locationCode, CancellationToken cancellationToken) =>
        db.Locations.AnyAsync(e => e.LocationCode == locationCode, cancellationToken);

    public Task<Store?> FindStoreAsync(Guid id, CancellationToken cancellationToken) =>
        db.Stores.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<bool> StoreCodeExistsAsync(string storeCode, CancellationToken cancellationToken) =>
        db.Stores.AnyAsync(e => e.StoreCode == storeCode, cancellationToken);

    public Task<Appointment?> FindAppointmentAsync(Guid id, CancellationToken cancellationToken) =>
        db.Appointments.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<bool> AppointmentCodeExistsAsync(Guid unitId, string appointmentCode, CancellationToken cancellationToken) =>
        db.Appointments.AnyAsync(e => e.UnitId == unitId && e.AppointmentCode == appointmentCode, cancellationToken);

    public void Add(object entity) => db.Add(entity);
}
