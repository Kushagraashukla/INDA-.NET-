using Inventory.Application.Modules.Administration;
using Inventory.Domain.Modules.Administration;
using Inventory.Domain.Modules.Identity;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence.DataAccess;

internal sealed class AdministrationReader(InventoryDbContext db) : IAdministrationReader
{
    public Task<bool> IsActiveLookupValueAsync(Guid valueId, string listCode, CancellationToken cancellationToken) =>
        db.LookupValues.AsNoTracking()
            .AnyAsync(v => v.Id == valueId && v.IsActive && v.LookupList!.ListCode == listCode, cancellationToken);

    public Task<string?> GetSettingValueAsync(string settingKey, CancellationToken cancellationToken) =>
        db.Settings.AsNoTracking()
            .Where(s => s.SettingKey == settingKey)
            .Select(s => (string?)s.SettingValue)
            .FirstOrDefaultAsync(cancellationToken);
}

internal sealed class AdministrationData(InventoryDbContext db) : IAdministrationData
{
    public async Task<IReadOnlyList<Setting>> GetSettingsAsync(CancellationToken cancellationToken) =>
        await db.Settings.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<Setting?> FindSettingAsync(string settingKey, CancellationToken cancellationToken) =>
        db.Settings.FirstOrDefaultAsync(s => s.SettingKey == settingKey, cancellationToken);

    public Task<LookupList?> FindLookupListAsync(string listCode, CancellationToken cancellationToken) =>
        db.LookupLists.FirstOrDefaultAsync(l => l.ListCode == listCode, cancellationToken);

    public async Task<IReadOnlyList<LookupList>> GetLookupListsAsync(CancellationToken cancellationToken) =>
        await db.LookupLists.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<LookupValue>> GetLookupValuesAsync(Guid lookupListId, CancellationToken cancellationToken) =>
        await db.LookupValues.AsNoTracking().Where(v => v.LookupListId == lookupListId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<LookupValue?> FindLookupValueAsync(Guid id, CancellationToken cancellationToken) =>
        db.LookupValues.FirstOrDefaultAsync(v => v.Id == id, cancellationToken);

    public Task<Term?> FindTermAsync(string termKey, string languageCode, CancellationToken cancellationToken) =>
        db.Terms.FirstOrDefaultAsync(t => t.TermKey == termKey && t.LanguageCode == languageCode, cancellationToken);

    public async Task<IReadOnlyList<Term>> GetTermsAsync(string languageCode, CancellationToken cancellationToken) =>
        await db.Terms.AsNoTracking().Where(t => t.LanguageCode == languageCode).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<bool> HasHumanUserAsync(CancellationToken cancellationToken) => db.Users.AnyAsync(u => !u.IsSystem, cancellationToken);

    public Task<Role?> FindRoleByCodeAsync(string roleCode, CancellationToken cancellationToken) =>
        db.Roles.FirstOrDefaultAsync(r => r.RoleCode == roleCode, cancellationToken);

    public async Task<IReadOnlyList<UserRole>> GetRoleGrantsAsync(Guid roleId, CancellationToken cancellationToken) =>
        await db.UserRoles.Where(g => g.RoleId == roleId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<bool> ApprovalRuleExistsAsync(string actionCode, CancellationToken cancellationToken) =>
        db.ApprovalRules.AnyAsync(r => r.ActionCode == actionCode, cancellationToken);

    public void Add(object entity) => db.Add(entity);
}
