namespace Inventory.Application.Modules.Administration;

/// <summary>Read access to Administration data used by other modules (lookups and settings).</summary>
public interface IAdministrationReader
{
    /// <summary>Whether <paramref name="valueId"/> is an active value of the lookup list <paramref name="listCode"/>.</summary>
    Task<bool> IsActiveLookupValueAsync(Guid valueId, string listCode, CancellationToken cancellationToken);

    /// <summary>Raw value of a setting, or null when the setting is not present.</summary>
    Task<string?> GetSettingValueAsync(string settingKey, CancellationToken cancellationToken);
}
