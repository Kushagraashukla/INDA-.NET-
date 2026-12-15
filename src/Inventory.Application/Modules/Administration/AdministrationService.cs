using System.Globalization;
using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Domain.Modules.Administration;
using Inventory.Domain.Modules.Identity;

namespace Inventory.Application.Modules.Administration;

/// <summary>Write access to Administration data (settings, lookups, terminology) and installation state.</summary>
public interface IAdministrationData
{
    Task<IReadOnlyList<Setting>> GetSettingsAsync(CancellationToken cancellationToken);

    Task<Setting?> FindSettingAsync(string settingKey, CancellationToken cancellationToken);

    Task<LookupList?> FindLookupListAsync(string listCode, CancellationToken cancellationToken);

    Task<IReadOnlyList<LookupList>> GetLookupListsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<LookupValue>> GetLookupValuesAsync(Guid lookupListId, CancellationToken cancellationToken);

    Task<LookupValue?> FindLookupValueAsync(Guid id, CancellationToken cancellationToken);

    Task<Term?> FindTermAsync(string termKey, string languageCode, CancellationToken cancellationToken);

    Task<IReadOnlyList<Term>> GetTermsAsync(string languageCode, CancellationToken cancellationToken);

    /// <summary>Whether any user other than the System actor exists (installation completed).</summary>
    Task<bool> HasHumanUserAsync(CancellationToken cancellationToken);

    Task<Role?> FindRoleByCodeAsync(string roleCode, CancellationToken cancellationToken);

    /// <summary>Grants of a role (tracked).</summary>
    Task<IReadOnlyList<UserRole>> GetRoleGrantsAsync(Guid roleId, CancellationToken cancellationToken);

    /// <summary>Whether any approval rule exists for the action (seeding never overrides configured rules).</summary>
    Task<bool> ApprovalRuleExistsAsync(string actionCode, CancellationToken cancellationToken);

    void Add(object entity);
}

public sealed record SettingView(string Key, string Value, string ValueTypeCode, string? Description, bool IsSystem);

public sealed record LookupValueView(Guid Id, string ValueCode, string Name, string? NameLocal, int SortOrder, bool IsActive);

public sealed record LookupListView(string ListCode, string Name, bool IsSystem, IReadOnlyList<LookupValueView> Values);

public sealed record CreateLookupValue(string ListCode, string ValueCode, string Name, string? NameLocal, int SortOrder);

/// <summary>
/// Settings, lookup values and terminology (CR-17, CR-18). Values are validated against the
/// setting's type and, for enumerations, its allowed values. Nothing is ever deleted: lookup values
/// are deactivated.
/// </summary>
public sealed class AdministrationService(IAdministrationData data, IAccessControl access, IUnitOfWork unitOfWork)
{
    /// <summary>Allowed values of the ENUM settings (§12.1).</summary>
    public static readonly IReadOnlyDictionary<string, string[]> EnumSettings = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        [SettingKeys.PeriodLength] = ["DAILY", "WEEKLY", "MONTHLY"],
        [SettingKeys.ApprovalDefaultWhenNoRule] = ["REQUIRED", "NOT_REQUIRED"],
        [SettingKeys.DefaultLanguage] = [TermLanguages.English, TermLanguages.Hindi],
    };

    public async Task<IReadOnlyList<SettingView>> GetSettingsAsync(CancellationToken cancellationToken)
    {
        await access.DemandInstallationWideAsync(PermissionCatalog.SettingsManage, cancellationToken).ConfigureAwait(false);
        return [.. (await data.GetSettingsAsync(cancellationToken).ConfigureAwait(false))
            .OrderBy(s => s.SettingKey, StringComparer.Ordinal)
            .Select(s => new SettingView(s.SettingKey, s.SettingValue, s.ValueTypeCode, s.Description, s.IsSystem))];
    }

    public async Task SetSettingAsync(string key, string value, CancellationToken cancellationToken)
    {
        await access.DemandInstallationWideAsync(PermissionCatalog.SettingsManage, cancellationToken).ConfigureAwait(false);
        var setting = await data.FindSettingAsync(key, cancellationToken).ConfigureAwait(false)
            ?? throw new BusinessRuleException("adm.setting.unknown", $"Unknown setting '{key}'.");
        Guard.Rule(setting.SettingKey != SettingKeys.InstallationId, "adm.setting.read_only", "The installation identifier cannot be changed.");
        var text = (value ?? string.Empty).Trim();
        Validate(setting.SettingKey, setting.ValueTypeCode, text);
        setting.SettingValue = text;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Lookup lists with their values; readable by any signed-in user (needed to fill forms).</summary>
    public async Task<IReadOnlyList<LookupListView>> GetLookupListsAsync(CancellationToken cancellationToken)
    {
        await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        var result = new List<LookupListView>();
        foreach (var list in (await data.GetLookupListsAsync(cancellationToken).ConfigureAwait(false)).OrderBy(l => l.ListCode, StringComparer.Ordinal))
        {
            var values = await data.GetLookupValuesAsync(list.Id, cancellationToken).ConfigureAwait(false);
            result.Add(new LookupListView(list.ListCode, list.Name, list.IsSystem, [.. values.OrderBy(v => v.SortOrder).ThenBy(v => v.ValueCode, StringComparer.Ordinal)
                .Select(v => new LookupValueView(v.Id, v.ValueCode, v.Name, v.NameLocal, v.SortOrder, v.IsActive))]));
        }

        return result;
    }

    public async Task<Guid> CreateLookupValueAsync(CreateLookupValue command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await access.DemandInstallationWideAsync(PermissionCatalog.SettingsManage, cancellationToken).ConfigureAwait(false);
        var list = await data.FindLookupListAsync(command.ListCode, cancellationToken).ConfigureAwait(false)
            ?? throw new BusinessRuleException("adm.lookup.list", $"Unknown lookup list '{command.ListCode}'.");
        var code = Guard.Required(command.ValueCode, "Value code").ToUpperInvariant();
        Guard.Rule(
            !(await data.GetLookupValuesAsync(list.Id, cancellationToken).ConfigureAwait(false)).Any(v => v.ValueCode == code),
            "adm.lookup.duplicate",
            $"The list already has the value '{code}'.");
        var value = new LookupValue
        {
            LookupListId = list.Id, ValueCode = code, Name = Guard.Required(command.Name, "Name"), NameLocal = Guard.Optional(command.NameLocal), SortOrder = command.SortOrder,
        };
        data.Add(value);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return value.Id;
    }

    /// <summary>Lookup values are deactivated rather than deleted, so historical references stay valid.</summary>
    public async Task SetLookupValueActiveAsync(Guid valueId, bool isActive, CancellationToken cancellationToken)
    {
        await access.DemandInstallationWideAsync(PermissionCatalog.SettingsManage, cancellationToken).ConfigureAwait(false);
        var value = Guard.Found(await data.FindLookupValueAsync(valueId, cancellationToken).ConfigureAwait(false), "Lookup value", valueId);
        value.IsActive = isActive;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyDictionary<string, string>> GetTermsAsync(string languageCode, CancellationToken cancellationToken)
    {
        await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        Guard.Rule(TermLanguages.All.Contains(languageCode), "adm.term.language", "Unknown language.");
        return (await data.GetTermsAsync(languageCode, cancellationToken).ConfigureAwait(false)).ToDictionary(t => t.TermKey, t => t.TermText, StringComparer.Ordinal);
    }

    /// <summary>Sets (adds or replaces) the text of a term in a language.</summary>
    public async Task SetTermAsync(string termKey, string languageCode, string text, CancellationToken cancellationToken)
    {
        await access.DemandInstallationWideAsync(PermissionCatalog.SettingsManage, cancellationToken).ConfigureAwait(false);
        var key = Guard.Required(termKey, "Term key");
        Guard.Rule(TermLanguages.All.Contains(languageCode), "adm.term.language", "Unknown language.");
        var value = Guard.Required(text, "Text");
        if (await data.FindTermAsync(key, languageCode, cancellationToken).ConfigureAwait(false) is { } term)
        {
            term.TermText = value;
        }
        else
        {
            data.Add(new Term { TermKey = key, LanguageCode = languageCode, TermText = value });
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public static void Validate(string key, string valueTypeCode, string value)
    {
        var valid = valueTypeCode switch
        {
            SettingValueTypes.Integer => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0,
            SettingValueTypes.Boolean => value is "true" or "false",
            SettingValueTypes.Date => DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
            SettingValueTypes.Time => value.Length == 0 || TimeOnly.TryParseExact(value, ["HH:mm", "HHmm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
            SettingValueTypes.Enum => EnumSettings.TryGetValue(key, out var allowed) && allowed.Contains(value),
            _ when key == SettingKeys.TimezoneOffset => SettingKeys.IsValidOffset(value),
            _ when key == SettingKeys.BackupTargetPath => value.Length == 0 || IsLocalFolder(value),
            _ => true,
        };
        Guard.Rule(valid, "adm.setting.value", $"'{value}' is not a valid value for {key} ({valueTypeCode}).");
    }

    /// <summary>Backups stay on this machine: an absolute local path, never a network (UNC) path (ADR-13).</summary>
    private static bool IsLocalFolder(string value) =>
        Path.IsPathFullyQualified(value) && !value.StartsWith(@"\\", StringComparison.Ordinal) && !value.StartsWith("//", StringComparison.Ordinal)
        && value.IndexOfAny(Path.GetInvalidPathChars()) < 0;
}
