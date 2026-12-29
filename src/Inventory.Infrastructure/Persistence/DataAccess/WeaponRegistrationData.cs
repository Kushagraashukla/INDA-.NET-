using Inventory.Application.Modules.Receipts;
using Inventory.Domain.Modules.Organization;
using Inventory.Domain.Modules.Receipts;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence.DataAccess;

internal sealed class WeaponRegistrationData(InventoryDbContext db) : IWeaponRegistrationData
{
    private static readonly string[] OpenStatuses = [WeaponRegistrationStatuses.PendingVerification, WeaponRegistrationStatuses.Returned, WeaponRegistrationStatuses.Approved];

    public Task<WeaponRegistration?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.WeaponRegistrations.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<WeaponRegistration?> FindBySubmissionKeyAsync(Guid userId, string key, CancellationToken cancellationToken) =>
        db.WeaponRegistrations.FirstOrDefaultAsync(r => r.SubmittedByUserId == userId && r.SubmissionKey == key, cancellationToken);

    public async Task<IReadOnlyList<WeaponRegistrationLine>> LinesAsync(Guid registrationId, CancellationToken cancellationToken) =>
        await db.WeaponRegistrationLines.Where(l => l.RegistrationId == registrationId).OrderBy(l => l.LineNo).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<WeaponRegistrationEvent>> EventsAsync(Guid registrationId, CancellationToken cancellationToken) =>
        await db.WeaponRegistrationEvents.AsNoTracking().Where(e => e.RegistrationId == registrationId).OrderBy(e => e.OccurredAt).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<WeaponRegistration>> ListAsync(Guid unitId, CancellationToken cancellationToken) =>
        await db.WeaponRegistrations.AsNoTracking().Where(r => r.UnitId == unitId).OrderByDescending(r => r.SubmittedAt).Take(500).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<WeaponRegistration>> OpenAsync(CancellationToken cancellationToken) =>
        await db.WeaponRegistrations.AsNoTracking().Where(r => OpenStatuses.Contains(r.StatusCode)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<(Guid RegistrationId, Guid ItemTypeId, int Count)>> LineSummaryAsync(IReadOnlyCollection<Guid> registrationIds, CancellationToken cancellationToken)
    {
        var rows = await db.WeaponRegistrationLines.AsNoTracking().Where(l => registrationIds.Contains(l.RegistrationId))
            .GroupBy(l => new { l.RegistrationId, l.ItemTypeId }).Select(g => new { g.Key.RegistrationId, g.Key.ItemTypeId, Count = g.Count() })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(r => (r.RegistrationId, r.ItemTypeId, r.Count)).ToList();
    }

    public Task<bool> SerialOnOpenRegistrationAsync(Guid itemTypeId, string serialNumber, Guid exceptRegistrationId, CancellationToken cancellationToken) =>
        (from l in db.WeaponRegistrationLines.AsNoTracking()
         join r in db.WeaponRegistrations.AsNoTracking() on l.RegistrationId equals r.Id
         where l.ItemTypeId == itemTypeId && l.SerialNumber == serialNumber && r.Id != exceptRegistrationId && OpenStatuses.Contains(r.StatusCode)
         select l.Id).AnyAsync(cancellationToken);

    public async Task<string?> RoleNamesOfUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        var names = await (from g in db.UserRoles.AsNoTracking()
                           join role in db.Roles.AsNoTracking() on g.RoleId equals role.Id
                           where g.UserId == userId
                           select role.Name).Distinct().ToListAsync(cancellationToken).ConfigureAwait(false);
        return names.Count == 0 ? null : string.Join(", ", names.Order());
    }

    public Task<string?> DocumentNumberAsync(Guid documentId, CancellationToken cancellationToken) =>
        db.Documents.AsNoTracking().Where(d => d.Id == documentId).Select(d => d.DocumentNumber).FirstOrDefaultAsync(cancellationToken);

    public async Task<string> UserDisplayNameAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.DisplayName).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false) ?? string.Empty;

    public async Task<IReadOnlyList<Unit>> UnitsAsync(CancellationToken cancellationToken) =>
        await db.Units.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Store>> ActiveStoresAsync(CancellationToken cancellationToken) =>
        await db.Stores.AsNoTracking().Where(s => s.IsActive).OrderBy(s => s.Name).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(object entity) => db.Add(entity);

    public void Remove(object entity) => db.Remove(entity);
}
