using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Localization;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

// ---------------------------------------------------------------- Audit records

public sealed record AuditRow(long Id, DateTime At, string Actor, string Action, string Table, string Record, string Changes, string? Reason);

public sealed record SecurityRow(long Id, DateTime At, string Event, string User, string Details);

public enum AuditTab
{
    Changes,
    Security,
}

/// <summary>The audit trail (every recorded change, who and when) and security events (sign-ins, lockouts, restores). Read-only.</summary>
public sealed partial class AuditLogViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.AuditLog";

    public override string GroupKey => "Nav.Group.Reports";

    public override string? SubtitleKey => "Audit.Subtitle";

    public PagedList<AuditListItem, AuditRow> Changes { get; } = new(
        (q, ct) => context.Api.AuditAsync(q, ct),
        a => new AuditRow(a.EntryId, a.OccurredAt, a.ActorUsername, a.ActionCode, a.TableName, a.RecordId, Compact(a.ChangesJson), a.Reason),
        sort: "entryId", descending: true);

    public PagedList<SecurityEventListItem, SecurityRow> Security { get; } = new(
        (q, ct) => context.Api.SecurityEventsAsync(q, ct),
        e => new SecurityRow(e.EventId, e.OccurredAt, e.EventTypeCode, e.Username ?? "—", Compact(e.DetailsJson)),
        sort: "eventId", descending: true);

    [ObservableProperty]
    public partial AuditTab Tab { get; set; }

    [ObservableProperty]
    public partial AuditRow? SelectedChange { get; set; }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        await Changes.LoadAsync(ct);
        await Security.LoadAsync(ct);
        return true;
    }

    /// <summary>One-line, readable form of a JSON change set ("field: old → new").</summary>
    internal static string Compact(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return "—";
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return json;
            }

            return string.Join("; ", doc.RootElement.EnumerateObject().Take(8).Select(p => $"{p.Name}: {Value(p.Value)}"));
        }
        catch (JsonException)
        {
            return json;
        }

        static string Value(JsonElement e) => e.ValueKind switch
        {
            // The audit trail stores each changed column as [old, new]; an insert has no old value.
            JsonValueKind.Array when e.GetArrayLength() == 2 && e[0].ValueKind == JsonValueKind.Null => Scalar(e[1]),
            JsonValueKind.Array when e.GetArrayLength() == 2 => $"{Scalar(e[0])} → {Scalar(e[1])}",
            _ => Scalar(e),
        };

        static string Scalar(JsonElement e) => e.ValueKind switch
        {
            JsonValueKind.Null => "∅",
            JsonValueKind.String => e.GetString() ?? string.Empty,
            JsonValueKind.Object or JsonValueKind.Array => "…",
            _ => e.ToString(),
        };
    }
}

// ---------------------------------------------------------------- Organization

public sealed record UnitNode(UnitListItem Unit, int Depth, string Level)
{
    public double Indent => Depth * 18;
}

public sealed record StoreRow(string Code, string Name, string Location, bool IsActive);

/// <summary>The organizational hierarchy, locations and the working unit's stores. Creating units, locations and stores uses the API (organization permission).</summary>
public sealed partial class OrganizationViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.Organization";

    public override string GroupKey => "Nav.Group.Admin";

    public override string? SubtitleKey => "Organization.Subtitle";

    public ObservableCollection<UnitNode> Units { get; } = [];

    public ObservableCollection<LocationListItem> Locations { get; } = [];

    public ObservableCollection<StoreRow> Stores { get; } = [];

    public ObservableCollection<LevelTypeListItem> Levels { get; } = [];

    [ObservableProperty]
    public partial UnitNode? SelectedUnit { get; set; }

    [ObservableProperty]
    public partial string? NewUnitCode { get; set; }

    [ObservableProperty]
    public partial string? NewUnitName { get; set; }

    [ObservableProperty]
    public partial string? NewUnitShortName { get; set; }

    [ObservableProperty]
    public partial LevelTypeListItem? NewUnitLevel { get; set; }

    [ObservableProperty]
    public partial string? NewLocationCode { get; set; }

    [ObservableProperty]
    public partial string? NewLocationName { get; set; }

    [ObservableProperty]
    public partial string? NewStoreCode { get; set; }

    [ObservableProperty]
    public partial string? NewStoreName { get; set; }

    [ObservableProperty]
    public partial LocationListItem? NewStoreLocation { get; set; }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var levels = await Api.LevelTypesAsync(ct);
        var units = await Api.UnitsAsync(ct);
        var locations = await Api.LocationsAsync(ct);
        Levels.Clear();
        foreach (var l in levels.OrderBy(l => l.RankOrder))
        {
            Levels.Add(l);
        }

        var levelNames = levels.ToDictionary(l => l.Id, l => l.Name);
        var depth = new Dictionary<Guid, int>();
        Units.Clear();
        foreach (var u in CapabilityProbe.TopDown(units))
        {
            var d = u.ParentUnitId is { } p && depth.TryGetValue(p, out var pd) ? pd + 1 : 0;
            depth[u.Id] = d;
            Units.Add(new UnitNode(u, d, levelNames.GetValueOrDefault(u.LevelTypeId, "—")));
        }

        Locations.Clear();
        foreach (var l in locations)
        {
            Locations.Add(l);
        }

        Stores.Clear();
        try
        {
            var stores = await Api.StoresAsync(new ListQuery(Take: 200, UnitId: UnitId, Sort: "storeCode"), ct);
            var locationNames = locations.ToDictionary(l => l.Id, l => l.Name);
            foreach (var s in stores.Items)
            {
                Stores.Add(new StoreRow(s.StoreCode, s.Name, locationNames.GetValueOrDefault(s.LocationId, "—"), s.IsActive));
            }
        }
        catch (ApiException ex) when (ex.Kind == ApiErrorKind.Forbidden)
        {
            // stores of this unit are not readable with this account
        }

        SelectedUnit ??= Units.FirstOrDefault(u => u.Unit.Id == UnitId);
        return Units.Count > 0;
    }

    [RelayCommand]
    private async Task AddUnitAsync(CancellationToken ct)
    {
        if (SelectedUnit is null || NewUnitLevel is null || string.IsNullOrWhiteSpace(NewUnitCode) || string.IsNullOrWhiteSpace(NewUnitName))
        {
            ActionMessage = UserMessage.Validation(L["Organization.Problem.Unit"]);
            return;
        }

        if (await RunActionAsync(() => Api.CreateUnitAsync(new CreateUnit(NewUnitLevel.Id, SelectedUnit.Unit.Id, NewUnitCode.Trim(), NewUnitName.Trim(), Blank(NewUnitShortName), null), ct)))
        {
            Announce(UserMessage.Success(L.Format("Organization.UnitAdded", NewUnitName.Trim(), SelectedUnit.Unit.Name)), L.Format("Organization.UnitAdded", NewUnitName.Trim(), SelectedUnit.Unit.Name));
            NewUnitCode = NewUnitName = NewUnitShortName = null;
            var units = await Api.UnitsAsync(ct);
            Session.Units.Clear();
            foreach (var u in CapabilityProbe.TopDown(units))
            {
                Session.Units.Add(u);
            }

            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task AddLocationAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(NewLocationCode) || string.IsNullOrWhiteSpace(NewLocationName))
        {
            ActionMessage = UserMessage.Validation(L["Organization.Problem.Location"]);
            return;
        }

        if (await RunActionAsync(() => Api.CreateLocationAsync(new CreateLocation(NewLocationCode.Trim(), NewLocationName.Trim(), null, UnitId), ct)))
        {
            Announce(UserMessage.Success(L.Format("Organization.LocationAdded", NewLocationName.Trim())));
            NewLocationCode = NewLocationName = null;
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task AddStoreAsync(CancellationToken ct)
    {
        if (NewStoreLocation is null || string.IsNullOrWhiteSpace(NewStoreCode) || string.IsNullOrWhiteSpace(NewStoreName))
        {
            ActionMessage = UserMessage.Validation(L["Organization.Problem.Store"]);
            return;
        }

        if (await RunActionAsync(() => Api.CreateStoreAsync(new CreateStore(NewStoreCode.Trim(), NewStoreName.Trim(), UnitId, NewStoreLocation.Id, null, null), ct)))
        {
            Announce(UserMessage.Success(L.Format("Organization.StoreAdded", NewStoreName.Trim(), UnitName)));
            NewStoreCode = NewStoreName = null;
            await Reference.LoadAsync(ct);
            await LoadSafelyAsync(ct);
        }
    }

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

// ---------------------------------------------------------------- Users

public sealed record UserRow(UserListItem User)
{
    public bool IsActive => User.StatusCode == "ACTIVE";

    public bool IsLocked => User.LockoutUntilAt is { } until && until > DateTime.UtcNow;
}

public sealed record GrantRow(string Role, string Scope, bool IncludeSubunits, DateOnly From, DateOnly? To);

/// <summary>User accounts: create, reset password (the user must change it at next sign-in), enable/disable, and see role grants.</summary>
public sealed partial class UsersViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.Users";

    public override string GroupKey => "Nav.Group.Admin";

    public override string? SubtitleKey => "Users.Subtitle";

    public PagedList<UserListItem, UserRow> List { get; } = new((q, ct) => context.Api.UsersAsync(q, ct), u => new UserRow(u), sort: "username");

    public ObservableCollection<GrantRow> Grants { get; } = [];

    [ObservableProperty]
    public partial UserRow? Selected { get; set; }

    [ObservableProperty]
    public partial string? NewUsername { get; set; }

    [ObservableProperty]
    public partial string? NewDisplayName { get; set; }

    [ObservableProperty]
    public partial string? NewPassword { get; set; }

    [ObservableProperty]
    public partial bool IsCreating { get; set; }

    public bool CanSeeGrants => Session.Can(Capability.RoleManage);

    protected override Task<bool> LoadAsync(CancellationToken ct) => List.LoadAsync(ct);

    partial void OnSelectedChanged(UserRow? value) => _ = LoadGrantsAsync(value);

    private async Task LoadGrantsAsync(UserRow? row)
    {
        Grants.Clear();
        if (row is null || !CanSeeGrants)
        {
            return;
        }

        await RunActionAsync(async () =>
        {
            foreach (var g in await Api.RoleGrantsAsync(row.User.Id, CancellationToken.None))
            {
                Grants.Add(new GrantRow(g.RoleCode, Session.PathOf(g.ScopeUnitId), g.IncludeSubunits, g.ValidFrom, g.ValidTo));
            }
        });
    }

    [RelayCommand]
    private void StartCreate()
    {
        NewUsername = NewDisplayName = NewPassword = null;
        IsCreating = true;
    }

    [RelayCommand]
    private void CancelCreate() => IsCreating = false;

    [RelayCommand]
    private async Task CreateAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(NewUsername) || string.IsNullOrWhiteSpace(NewDisplayName) || string.IsNullOrEmpty(NewPassword))
        {
            ActionMessage = UserMessage.Validation(L["Users.Problem.Create"]);
            return;
        }

        var username = NewUsername.Trim();
        if (await RunActionAsync(() => Api.CreateUserAsync(new CreateUser(username, NewDisplayName.Trim(), NewPassword, null), ct)))
        {
            NewPassword = null;
            IsCreating = false;
            Announce(UserMessage.Success(L.Format("Users.Created", username), L["Users.Created.Detail"]), L.Format("Users.Created", username));
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task ResetPasswordAsync(CancellationToken ct)
    {
        if (Selected is not { } row)
        {
            return;
        }

        var temporary = await Dialogs.PromptAsync(new PromptRequest(L["Users.Reset.Title"], L.Format("Users.Reset.Message", row.User.Username), L["Users.Reset.Label"],
            L["Users.Reset.Confirm"], IsPassword: true));
        if (temporary is not null && await RunActionAsync(() => Api.ResetPasswordAsync(row.User.Id, temporary, ct)))
        {
            Announce(UserMessage.Success(L.Format("Users.Reset.Done", row.User.Username), L["Users.Reset.Done.Detail"]), L.Format("Users.Reset.Done", row.User.Username));
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task ToggleStatusAsync(CancellationToken ct)
    {
        if (Selected is not { } row)
        {
            return;
        }

        var disable = row.IsActive;
        if (disable && row.User.Id == Session.UserId)
        {
            ActionMessage = UserMessage.Validation(L["Users.Problem.Self"]);
            return;
        }

        var confirmed = await Dialogs.ConfirmAsync(new ConfirmRequest(
            L[disable ? "Users.Disable.Title" : "Users.Enable.Title"],
            L.Format(disable ? "Users.Disable.Message" : "Users.Enable.Message", row.User.DisplayName, row.User.Username),
            L[disable ? "Users.Disable.Confirm" : "Users.Enable.Confirm"], IsDestructive: disable));
        if (confirmed && await RunActionAsync(() => Api.SetUserStatusAsync(row.User.Id, disable ? "DISABLED" : "ACTIVE", ct)))
        {
            Announce(UserMessage.Success(L.Format(disable ? "Users.Disabled" : "Users.Enabled", row.User.Username)), L.Format(disable ? "Users.Disabled" : "Users.Enabled", row.User.Username));
            await LoadSafelyAsync(ct);
        }
    }
}

// ---------------------------------------------------------------- Roles and permissions

public sealed partial class PermissionToggle(PermissionListItem permission, bool granted) : ObservableObject
{
    public PermissionListItem Permission { get; } = permission;

    public string Code => Permission.PermissionCode;

    public string Description => Loc.Instance[$"Permission.{Permission.PermissionCode}"] is { } t && !t.StartsWith('[') ? t : Permission.Description;

    public string Module => Loc.Instance[$"Module.{Permission.ModuleCode}"];

    [ObservableProperty]
    public partial bool IsGranted { get; set; } = granted;
}

/// <summary>
/// Roles, the permissions each holds, and granting a role to a user for a unit. Permission changes
/// are sent one at a time and confirmed, so every change is an audited, deliberate act.
/// </summary>
public sealed partial class RolesViewModel(PageContext context) : PageViewModel(context)
{
    private IReadOnlyList<PermissionListItem> _permissions = [];

    public override string TitleKey => "Nav.Roles";

    public override string GroupKey => "Nav.Group.Admin";

    public override string? SubtitleKey => "Roles.Subtitle";

    public ObservableCollection<RoleListItem> Roles { get; } = [];

    public ObservableCollection<PermissionToggle> Permissions { get; } = [];

    public ObservableCollection<UserListItem> Users { get; } = [];

    public IReadOnlyList<UnitListItem> Units => Session.Units;

    [ObservableProperty]
    public partial RoleListItem? Selected { get; set; }

    [ObservableProperty]
    public partial UserListItem? GrantUser { get; set; }

    [ObservableProperty]
    public partial UnitListItem? GrantUnit { get; set; }

    [ObservableProperty]
    public partial bool GrantIncludeSubunits { get; set; } = true;

    [ObservableProperty]
    public partial DateTime? GrantFrom { get; set; } = DateTime.Today;

    [ObservableProperty]
    public partial string? NewRoleCode { get; set; }

    [ObservableProperty]
    public partial string? NewRoleName { get; set; }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var selectedId = Selected?.Id;
        _permissions = await Api.PermissionsAsync(ct);
        var roles = await Api.RolesAsync(new ListQuery(Take: 200, Sort: "name"), ct);
        Roles.Clear();
        foreach (var r in roles.Items)
        {
            Roles.Add(r);
        }

        if (Session.Can(Capability.UserManage) && Users.Count == 0)
        {
            var users = await Api.UsersAsync(new ListQuery(Take: 200, Sort: "username"), ct);
            foreach (var u in users.Items)
            {
                Users.Add(u);
            }
        }

        GrantUnit ??= Session.CurrentUnit;
        Selected = Roles.FirstOrDefault(r => r.Id == selectedId) ?? Roles.FirstOrDefault();
        return Roles.Count > 0;
    }

    partial void OnSelectedChanged(RoleListItem? value)
    {
        Permissions.Clear();
        if (value is null)
        {
            return;
        }

        foreach (var p in _permissions.OrderBy(p => p.ModuleCode, StringComparer.Ordinal).ThenBy(p => p.PermissionCode, StringComparer.Ordinal))
        {
            Permissions.Add(new PermissionToggle(p, value.Permissions.Contains(p.PermissionCode)));
        }
    }

    [RelayCommand]
    private async Task TogglePermissionAsync(PermissionToggle? toggle)
    {
        if (toggle is null || Selected is not { } role)
        {
            return;
        }

        var grant = toggle.IsGranted; // the checkbox already shows the requested state
        var confirmed = await Dialogs.ConfirmAsync(new ConfirmRequest(
            L[grant ? "Roles.Grant.Title" : "Roles.Revoke.Title"],
            L.Format(grant ? "Roles.Grant.Message" : "Roles.Revoke.Message", toggle.Description, role.Name),
            L[grant ? "Roles.Grant.Confirm" : "Roles.Revoke.Confirm"], IsDestructive: !grant,
            Consequence: L["Roles.Change.Consequence"]));
        if (!confirmed || !await RunActionAsync(() => grant
                ? Api.GrantPermissionAsync(role.Id, toggle.Code, CancellationToken.None)
                : Api.RevokePermissionAsync(role.Id, toggle.Code, CancellationToken.None)))
        {
            toggle.IsGranted = !grant; // put the box back: nothing changed
            return;
        }

        Announce(UserMessage.Success(L.Format(grant ? "Roles.Granted" : "Roles.Revoked", toggle.Description, role.Name)), L.Format(grant ? "Roles.Granted" : "Roles.Revoked", toggle.Description, role.Name));
        await LoadSafelyAsync(CancellationToken.None);
    }

    [RelayCommand]
    private async Task CreateRoleAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(NewRoleCode) || string.IsNullOrWhiteSpace(NewRoleName))
        {
            ActionMessage = UserMessage.Validation(L["Roles.Problem.Create"]);
            return;
        }

        if (await RunActionAsync(() => Api.CreateRoleAsync(new CreateRole(NewRoleCode.Trim().ToUpperInvariant(), NewRoleName.Trim(), null), ct)))
        {
            Announce(UserMessage.Success(L.Format("Roles.Created", NewRoleName.Trim())));
            NewRoleCode = NewRoleName = null;
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task GrantRoleAsync(CancellationToken ct)
    {
        if (Selected is not { } role || GrantUser is null || GrantUnit is null || GrantFrom is null)
        {
            ActionMessage = UserMessage.Validation(L["Roles.Problem.Grant"]);
            return;
        }

        var scope = Session.PathOf(GrantUnit.Id) + (GrantIncludeSubunits ? " " + L["Roles.AndBelow"] : string.Empty);
        var confirmed = await Dialogs.ConfirmAsync(new ConfirmRequest(
            L["Roles.GrantRole.Title"], L.Format("Roles.GrantRole.Message", role.Name, GrantUser.DisplayName, scope), L["Roles.GrantRole.Confirm"],
            [new(L["Roles.Field.Permissions"], string.Join(", ", role.Permissions))], Consequence: L["Roles.Change.Consequence"]));
        if (confirmed && await RunActionAsync(() => Api.GrantRoleAsync(new GrantRole(GrantUser.Id, role.Id, GrantUnit.Id, GrantIncludeSubunits, DateOnly.FromDateTime(GrantFrom.Value), null), ct)))
        {
            Announce(UserMessage.Success(L.Format("Roles.RoleGranted", role.Name, GrantUser.DisplayName)), L.Format("Roles.RoleGranted", role.Name, GrantUser.DisplayName));
        }
    }
}

// ---------------------------------------------------------------- Settings and lookup values

public sealed partial class SettingRow(SettingView setting) : ObservableObject
{
    public SettingView Setting { get; } = setting;

    public string Label => Loc.Instance[$"Setting.{Setting.Key}"] is { } t && !t.StartsWith('[') ? t : Setting.Description ?? Setting.Key;

    public bool IsReadOnly => Setting.Key == "INSTALLATION_ID";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChanged))]
    public partial string Value { get; set; } = setting.Value;

    public bool IsChanged => Value != Setting.Value;
}

/// <summary>Installation settings (validated by the API) and the lookup lists used in forms (ranks, units of measure, …).</summary>
public sealed partial class SettingsViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.Settings";

    public override string GroupKey => "Nav.Group.Admin";

    public override string? SubtitleKey => "Settings.Subtitle";

    public ObservableCollection<SettingRow> Settings { get; } = [];

    public ObservableCollection<LookupListView> Lists { get; } = [];

    [ObservableProperty]
    public partial LookupListView? SelectedList { get; set; }

    [ObservableProperty]
    public partial string? NewValueCode { get; set; }

    [ObservableProperty]
    public partial string? NewValueName { get; set; }

    [ObservableProperty]
    public partial string? NewValueNameLocal { get; set; }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var settings = await Api.SettingsAsync(ct);
        var lists = await Api.LookupsAsync(ct);
        Settings.Clear();
        foreach (var s in settings)
        {
            Settings.Add(new SettingRow(s));
        }

        var selected = SelectedList?.ListCode;
        Lists.Clear();
        foreach (var l in lists)
        {
            Lists.Add(l);
        }

        SelectedList = Lists.FirstOrDefault(l => l.ListCode == selected) ?? Lists.FirstOrDefault();
        return true;
    }

    [RelayCommand]
    private async Task SaveSettingAsync(SettingRow? row)
    {
        if (row is null || !row.IsChanged || row.IsReadOnly)
        {
            return;
        }

        var confirmed = await Dialogs.ConfirmAsync(new ConfirmRequest(L["Settings.Save.Title"], L.Format("Settings.Save.Message", row.Label), L["Common.Save"],
            [new(L["Settings.Field.Old"], row.Setting.Value), new(L["Settings.Field.New"], row.Value)]));
        if (confirmed && await RunActionAsync(() => Api.SetSettingAsync(row.Setting.Key, row.Value, CancellationToken.None)))
        {
            Announce(UserMessage.Success(L.Format("Settings.Saved", row.Label)), L.Format("Settings.Saved", row.Label));
            await LoadSafelyAsync(CancellationToken.None);
        }
    }

    [RelayCommand]
    private async Task AddValueAsync(CancellationToken ct)
    {
        if (SelectedList is not { } list || string.IsNullOrWhiteSpace(NewValueCode) || string.IsNullOrWhiteSpace(NewValueName))
        {
            ActionMessage = UserMessage.Validation(L["Settings.Problem.Value"]);
            return;
        }

        var order = (list.Values.Count == 0 ? 0 : list.Values.Max(v => v.SortOrder)) + 10;
        if (await RunActionAsync(() => Api.CreateLookupValueAsync(new CreateLookupValue(list.ListCode, NewValueCode.Trim(), NewValueName.Trim(),
                string.IsNullOrWhiteSpace(NewValueNameLocal) ? null : NewValueNameLocal.Trim(), order), ct)))
        {
            Announce(UserMessage.Success(L.Format("Settings.ValueAdded", NewValueName.Trim(), list.Name)));
            NewValueCode = NewValueName = NewValueNameLocal = null;
            await LoadSafelyAsync(ct);
            await Reference.LoadAsync(ct);
        }
    }

    [RelayCommand]
    private async Task ToggleValueAsync(LookupValueView? value)
    {
        if (value is null)
        {
            return;
        }

        if (await RunActionAsync(() => Api.SetLookupValueActiveAsync(value.Id, !value.IsActive, CancellationToken.None)))
        {
            Announce(UserMessage.Success(L.Format(value.IsActive ? "Settings.ValueRetired" : "Settings.ValueRestored", value.Name)));
            await LoadSafelyAsync(CancellationToken.None);
        }
    }
}

// ---------------------------------------------------------------- Backup, restore and ledger integrity

/// <summary>
/// Backups: create, verify (checksum and contents) and restore. Restore replaces the whole database,
/// so it needs the file name typed exactly — the same confirmation the API itself requires.
/// </summary>
public sealed partial class BackupsViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.Backups";

    public override string GroupKey => "Nav.Group.Admin";

    public override string? SubtitleKey => "Backups.Subtitle";

    public ObservableCollection<BackupManifest> Backups { get; } = [];

    [ObservableProperty]
    public partial BackupManifest? Selected { get; set; }

    [ObservableProperty]
    public partial UserMessage? Verification { get; set; }

    [ObservableProperty]
    public partial UserMessage? Integrity { get; set; }

    /// <summary>The integrity permission cannot be probed safely; the API decides when the check is run.</summary>
    public bool CanCheckIntegrity => true;

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var list = await Api.BackupsAsync(ct);
        Backups.Clear();
        foreach (var b in list.OrderByDescending(b => b.CreatedAt))
        {
            Backups.Add(b);
        }

        return true;
    }

    partial void OnSelectedChanged(BackupManifest? value) => Verification = null;

    [RelayCommand]
    private async Task CreateAsync(CancellationToken ct)
    {
        BackupManifest? created = null;
        if (await RunActionAsync(async () => created = await Api.CreateBackupAsync(ct, Guid.NewGuid().ToString("N"))))
        {
            Announce(UserMessage.Success(L.Format("Backups.Created", created!.FileName), L.Format("Backups.Created.Detail", created.SizeBytes / 1024)), L.Format("Backups.Created", created.FileName), created.FileName);
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task VerifyAsync(CancellationToken ct)
    {
        if (Selected is not { } b)
        {
            return;
        }

        BackupVerification? result = null;
        if (await RunActionAsync(async () => result = await Api.VerifyBackupAsync(b.FileName, ct)))
        {
            Verification = result!.IsValid
                ? UserMessage.Success(L.Format("Backups.Valid", b.FileName), L["Backups.Valid.Detail"])
                : new UserMessage(L.Format("Backups.Invalid", b.FileName), string.Join(" ", result.Problems), L["Backups.Invalid.Next"], MessageSeverity.Error);
        }
    }

    [RelayCommand]
    private async Task RestoreAsync(CancellationToken ct)
    {
        if (Selected is not { } b)
        {
            return;
        }

        var typed = await Dialogs.PromptAsync(new PromptRequest(
            L["Backups.Restore.Title"], L.Format("Backups.Restore.Message", b.CreatedAt.ToLocalTime().ToString("dd MMM yyyy, HHmm' Hrs'", L.Culture)),
            L.Format("Backups.Restore.Label", b.FileName), L["Backups.Restore.Confirm"], TypeToConfirm: b.FileName, IsDestructive: true));
        if (typed is null)
        {
            return;
        }

        if (await RunActionAsync(() => Api.RestoreBackupAsync(b.FileName, typed, ct, Guid.NewGuid().ToString("N"))))
        {
            Announce(UserMessage.Success(L.Format("Backups.Restored", b.FileName), L["Backups.Restored.Detail"]), L.Format("Backups.Restored", b.FileName), b.FileName);
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task CheckIntegrityAsync(CancellationToken ct)
    {
        IReadOnlyList<JsonElement>? differences = null;
        if (await RunActionAsync(async () => differences = await Api.LedgerIntegrityAsync(ct)))
        {
            Integrity = differences!.Count == 0
                ? UserMessage.Success(L["Backups.Integrity.Ok"], L["Backups.Integrity.Ok.Detail"])
                : new UserMessage(L.Format("Backups.Integrity.Differences", differences.Count), L["Backups.Integrity.Differences.Detail"], L["Backups.Integrity.Differences.Next"], MessageSeverity.Warning);
        }
    }
}

// ---------------------------------------------------------------- Preferences

/// <summary>Language, text size and theme for this Windows user (applied immediately, saved locally).</summary>
public sealed partial class PreferencesViewModel(PageContext context, ThemeService theme) : PageViewModel(context)
{
    public override string TitleKey => "Nav.Preferences";

    public override string GroupKey => "Nav.Group.Workspace";

    public override string? SubtitleKey => "Preferences.Subtitle";

    [ObservableProperty]
    public partial string Language { get; set; } = theme.Current.Language;

    [ObservableProperty]
    public partial string Theme { get; set; } = theme.Current.Theme;

    [ObservableProperty]
    public partial string TextSize { get; set; } = theme.Current.TextScale switch { >= 1.3 => "XL", >= 1.15 => "L", _ => "M" };

    protected override Task<bool> LoadAsync(CancellationToken ct) => Task.FromResult(true);

    partial void OnLanguageChanged(string value) => theme.SetLanguage(value);

    partial void OnThemeChanged(string value) => theme.SetTheme(value);

    partial void OnTextSizeChanged(string value) => theme.SetTextScale(value switch { "XL" => 1.3, "L" => 1.15, _ => 1.0 });
}
