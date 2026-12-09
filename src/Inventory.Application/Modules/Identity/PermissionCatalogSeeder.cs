using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Security;
using Inventory.Domain.Modules.Identity;

namespace Inventory.Application.Modules.Identity;

/// <summary>
/// Adds missing entries of <see cref="PermissionCatalog"/> to <c>idn_permission</c> ("seeded by the
/// application", T19). Idempotent; run by the installer/upgrade step, not by users.
/// </summary>
public sealed class PermissionCatalogSeeder(IIdentityData identity, IUnitOfWork unitOfWork)
{
    public async Task<int> SeedAsync(CancellationToken cancellationToken)
    {
        var existing = (await identity.GetPermissionCodesAsync(cancellationToken).ConfigureAwait(false)).ToHashSet(StringComparer.Ordinal);
        var added = 0;
        foreach (var (code, module, description) in PermissionCatalog.All.Where(p => !existing.Contains(p.Code)))
        {
            identity.Add(new Permission { PermissionCode = code, ModuleCode = module, Description = description });
            added++;
        }

        if (added > 0)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return added;
    }
}
