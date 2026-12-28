using Inventory.Application.Modules.Administration;

namespace Inventory.Application.Modules.Ammunition;

/// <summary>Which Item Catalogue categories hold ammunition types is the unit's decision (setting <c>AMMUNITION_CATEGORY_CODES</c>); nothing is assumed when it is empty.</summary>
public static class AmmunitionTypeRules
{
    public static async Task<IReadOnlyCollection<string>> CategoryCodesAsync(IAdministrationReader administration, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(administration);
        var raw = await administration.GetSettingValueAsync(SettingKeys.AmmunitionCategoryCodes, cancellationToken).ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(raw)
            ? []
            : raw.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }
}
