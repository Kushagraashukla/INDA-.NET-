using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Localization;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels;

public enum ShellMode
{
    /// <summary>Checking that the local API answers.</summary>
    Connecting,

    /// <summary>The API is not reachable; explain and offer to retry.</summary>
    Offline,

    /// <summary>No administrator exists yet (first-time setup).</summary>
    Setup,

    SignIn,

    /// <summary>The account must change its password before it may work.</summary>
    ChangePassword,

    /// <summary>Signed in: the main application.</summary>
    Workspace,
}

/// <summary>A navigation entry as shown in the rail (label follows the language).</summary>
public sealed partial class NavEntry(NavItem item) : ObservableObject
{
    public NavItem Item { get; } = item;

    public string Label => Loc.Instance[Item.LabelKey];

    public string Glyph => Item.Glyph;

    [ObservableProperty]
    public partial bool IsActive { get; set; }

    public void Refresh() => OnPropertyChanged(nameof(Label));
}

public sealed class NavSection(NavGroup group, IReadOnlyList<NavEntry> entries)
{
    public NavGroup Group { get; } = group;

    public IReadOnlyList<NavEntry> Entries { get; } = entries;

    public string Label => Loc.Instance[Group.LabelKey];
}

/// <summary>
/// The application frame: connection and session lifecycle, the working unit, permission-aware
/// navigation, breadcrumbs and the notification strip.
/// </summary>
public sealed partial class ShellViewModel : ObservableObject
{
    private readonly InventoryApi _api;
    private readonly ApiSession _apiSession;
    private readonly CapabilityProbe _probe;
    private readonly ReferenceData _reference;
    private readonly PreferenceStore _preferences;

    public ShellViewModel(
        InventoryApi api,
        ApiSession apiSession,
        UserSession session,
        CapabilityProbe probe,
        ReferenceData reference,
        Navigator navigator,
        StatusFeed feed,
        PreferenceStore preferences,
        SignInViewModel signIn,
        SetupViewModel setup,
        ChangePasswordViewModel changePassword)
    {
        _api = api;
        _apiSession = apiSession;
        _probe = probe;
        _reference = reference;
        _preferences = preferences;
        Session = session;
        Navigator = navigator;
        Feed = feed;
        SignIn = signIn;
        Setup = setup;
        ChangePassword = changePassword;

        SignIn.SignedIn += async (_, result) => await OnSignedInAsync(result);
        Setup.Completed += (_, username) =>
        {
            SignIn.Username = username;
            SignIn.Notice = UserMessage.Success(Loc.Instance["Setup.Done.Title"], Loc.Instance["Setup.Done.Detail"]);
            Mode = ShellMode.SignIn;
        };
        ChangePassword.Changed += async (_, _) => await EnterWorkspaceAsync();
        Session.ProfileSwitchRequested += async (_, grantId) => await SwitchProfileAsync(grantId);
        _apiSession.Expired += (_, _) => System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => EndSession(expired: true));
        Navigator.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Navigator.Current))
            {
                UpdateActiveEntry();
            }
        };
        Loc.Instance.PropertyChanged += (_, _) => OnLanguageChanged();
    }

    public UserSession Session { get; }

    public Navigator Navigator { get; }

    public StatusFeed Feed { get; }

    public SignInViewModel SignIn { get; }

    public SetupViewModel Setup { get; }

    public ChangePasswordViewModel ChangePassword { get; }

    public ObservableCollection<NavSection> Sections { get; } = [];

    [ObservableProperty]
    public partial ShellMode Mode { get; set; } = ShellMode.Connecting;

    [ObservableProperty]
    public partial bool IsSwitchingUnit { get; set; }

    [ObservableProperty]
    public partial bool IsUnitPickerOpen { get; set; }

    [ObservableProperty]
    public partial string? UnitFilter { get; set; }

    [ObservableProperty]
    public partial bool IsConnected { get; set; }

    public ObservableCollection<UnitChoice> UnitChoices { get; } = [];

    /// <summary>Portals the account holds a profile in (never more than its own grants).</summary>
    public ObservableCollection<PortalChoice> Portals { get; } = [];

    /// <summary>Profiles of the selected portal.</summary>
    public ObservableCollection<ProfileChoice> Profiles { get; } = [];

    [ObservableProperty]
    public partial PortalChoice? SelectedPortal { get; set; }

    [ObservableProperty]
    public partial ProfileChoice? SelectedProfile { get; set; }

    public bool HasProfiles => Portals.Count > 0;

    /// <summary>Name of the active profile and its portal, e.g. "Quartermaster · Quartermaster portal".</summary>
    public string ActiveProfileText => ActiveGrant is { } g
        ? $"{g.RoleName} · {Loc.Instance["Portal." + g.PortalCode]}"
        : Loc.Instance["Profile.None"];

    private ProfileGrant? ActiveGrant => Session.Profile is { ActiveUserRoleId: { } id } p ? p.Grants.FirstOrDefault(g => g.UserRoleId == id) : null;

    private bool _syncingProfiles;

    public string UnitPath => Session.CurrentUnit is { } u ? Session.PathOf(u.Id) : Loc.Instance["Shell.NoUnit"];

    public string UserInitials => Initials(Session.Profile?.DisplayName ?? Session.Username);

    /// <summary>Display name of the signed-in user (from the profile), falling back to the username.</summary>
    public string UserDisplayName => Session.Profile?.DisplayName is { Length: > 0 } name ? name : Session.Username;

    private static string Initials(string name)
    {
        var parts = name.Split([' ', '.', '_'], StringSplitOptions.RemoveEmptyEntries);
        return parts.Length switch
        {
            0 => "?",
            1 => parts[0][..Math.Min(2, parts[0].Length)].ToUpperInvariant(),
            _ => $"{char.ToUpperInvariant(parts[0][0])}{char.ToUpperInvariant(parts[1][0])}",
        };
    }

    /// <summary>Starts the application: checks the API, then shows setup or sign-in.</summary>
    [RelayCommand]
    public async Task StartAsync(CancellationToken ct)
    {
        Mode = ShellMode.Connecting;
        try
        {
            await _api.HealthAsync(ct);
            var setup = await _api.SetupStatusAsync(ct);
            IsConnected = true;
            Mode = setup.SetupPending ? ShellMode.Setup : ShellMode.SignIn;
            SignIn.Username ??= _preferences.Current.LastUsername;
        }
        catch (ApiException)
        {
            IsConnected = false;
            Mode = ShellMode.Offline;
        }
    }

    private async Task OnSignedInAsync(LoginResponse result)
    {
        Session.Start(result.UserId, SignIn.Username ?? string.Empty, DateTime.UtcNow);
        _preferences.Current.LastUsername = Session.Username;
        _preferences.Save();
        if (result.MustChangePassword)
        {
            ChangePassword.Reset(mandatory: true);
            Mode = ShellMode.ChangePassword;
            return;
        }

        await EnterWorkspaceAsync();
    }

    private async Task EnterWorkspaceAsync()
    {
        try
        {
            var units = await _api.UnitsAsync(CancellationToken.None);
            Session.Units.Clear();
            foreach (var unit in CapabilityProbe.TopDown(units))
            {
                Session.Units.Add(unit);
            }

            Session.Profile = await _probe.ProfileAsync(CancellationToken.None);
            var profileGrants = Session.Profile.Grants.Where(g => g.PortalCode is not null).ToList();
            if (profileGrants.Count > 0 && Session.Profile.ActiveUserRoleId is null)
            {
                // Start in the profile used last (one of the account's own grants); an account without general roles
                // starts in its first profile. Otherwise it starts with its general roles. The API records every switch.
                var remembered = _preferences.Current.LastProfileByUser.TryGetValue(Session.Username, out var lastProfile) ? lastProfile : (Guid?)null;
                var hasGeneral = Session.Profile.Grants.Any(g => g.PortalCode is null);
                var start = profileGrants.FirstOrDefault(g => g.UserRoleId == remembered) ?? (hasGeneral ? null : profileGrants[0]);
                if (start is not null)
                {
                    await _api.SwitchProfileAsync(start.UserRoleId, CancellationToken.None);
                    Session.Profile = await _probe.ProfileAsync(CancellationToken.None);
                }
            }

            var last = _preferences.Current.LastUnitByUser.TryGetValue(Session.Username, out var id) ? id : (Guid?)null;
            var initial = ActiveGrant is { } active && Session.Units.FirstOrDefault(u => u.Id == active.ScopeUnitId) is { } scopeUnit
                ? scopeUnit
                : CapabilityProbe.ChooseInitialUnit(Session.Profile, Session.Units, last);
            await ApplyUnitAsync(initial);
            BuildProfiles();
            Mode = ShellMode.Workspace;
            await Navigator.NavigateAsync(PageKey.Workspace, addToHistory: false);
        }
        catch (ApiException ex)
        {
            SignIn.Error = UserMessage.From(ex);
            await SignOutQuietlyAsync();
            Mode = ShellMode.SignIn;
        }
    }

    private async Task ApplyUnitAsync(UnitListItem? unit)
    {
        Session.Profile ??= await _probe.ProfileAsync(CancellationToken.None);
        var capabilities = CapabilityProbe.Resolve(Session.Profile, unit, Session.Units);
        Session.SetContext(unit, capabilities);
        await _reference.LoadAsync(CancellationToken.None);
        if (unit is not null)
        {
            _preferences.Current.LastUnitByUser[Session.Username] = unit.Id;
            _preferences.Save();
        }

        BuildNavigation();
        OnPropertyChanged(nameof(UnitPath));
        OnPropertyChanged(nameof(UserInitials));
        OnPropertyChanged(nameof(UserDisplayName));
    }

    private void BuildNavigation()
    {
        Sections.Clear();
        foreach (var group in NavigationCatalog.Groups)
        {
            var entries = group.Items.Where(i => i.IsAvailable(Session)).Select(i => new NavEntry(i)).ToList();
            if (entries.Count > 0)
            {
                Sections.Add(new NavSection(group, entries));
            }
        }

        UpdateActiveEntry();
    }

    private void UpdateActiveEntry()
    {
        var key = Navigator.Current?.Key;
        key = key switch
        {
            PageKey.DocumentDetail => PageKey.Transactions,
            PageKey.Inspection => PageKey.Inspections,
            PageKey.StockCount => PageKey.Reconciliation,
            PageKey.Demand => PageKey.Demands,
            _ => key,
        };

        foreach (var entry in Sections.SelectMany(s => s.Entries))
        {
            entry.IsActive = entry.Item.Key == key;
        }
    }

    [RelayCommand]
    private Task NavigateAsync(PageKey key) => Navigator.NavigateAsync(key);

    [RelayCommand]
    private Task GoBackAsync() => Navigator.GoBackAsync();

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (Navigator.Current?.RefreshCommand is { } refresh && refresh.CanExecute(null))
        {
            await refresh.ExecuteAsync(null);
        }
    }

    [RelayCommand]
    private void OpenUnitPicker()
    {
        UnitFilter = null;
        FilterUnits();
        IsUnitPickerOpen = true;
    }

    partial void OnUnitFilterChanged(string? value) => FilterUnits();

    private void FilterUnits()
    {
        UnitChoices.Clear();
        var filter = UnitFilter?.Trim();
        foreach (var unit in Session.Units.Where(u => u.IsActive))
        {
            var path = Session.PathOf(unit.Id);
            if (string.IsNullOrEmpty(filter) || path.Contains(filter, StringComparison.OrdinalIgnoreCase) || unit.UnitCode.Contains(filter, StringComparison.OrdinalIgnoreCase))
            {
                UnitChoices.Add(new UnitChoice(unit, path, Depth(unit), unit.Id == Session.CurrentUnit?.Id));
            }
        }
    }

    private int Depth(UnitListItem unit)
    {
        var depth = 0;
        for (var parent = unit.ParentUnitId; parent is not null && depth < 32; parent = Session.Units.FirstOrDefault(u => u.Id == parent)?.ParentUnitId)
        {
            depth++;
        }

        return depth;
    }

    [RelayCommand]
    private async Task SwitchUnitAsync(UnitChoice? choice)
    {
        IsUnitPickerOpen = false;
        if (choice is null || choice.Unit.Id == Session.CurrentUnit?.Id)
        {
            return;
        }

        IsSwitchingUnit = true;
        try
        {
            await ApplyUnitAsync(choice.Unit);
            Feed.Show(new UserMessage(Loc.Instance.Format("Shell.UnitSwitched", choice.Path), null, null, MessageSeverity.Info));
            var current = Navigator.Current?.Key ?? PageKey.Workspace;
            await Navigator.NavigateAsync(current switch { PageKey.DocumentDetail => PageKey.Transactions, PageKey.Inspection => PageKey.Inspections, PageKey.StockCount => PageKey.Reconciliation, PageKey.Demand => PageKey.Demands, _ => current }, addToHistory: false);
        }
        catch (ApiException ex)
        {
            Feed.Show(UserMessage.From(ex));
        }
        finally
        {
            IsSwitchingUnit = false;
        }
    }

    /// <summary>Fills the portal and profile pickers from the account's own grants.</summary>
    private void BuildProfiles()
    {
        _syncingProfiles = true;
        try
        {
            Portals.Clear();
            var grants = Session.Profile?.Grants.Where(g => g.PortalCode is not null).ToList() ?? [];
            foreach (var code in grants.Select(g => g.PortalCode!).Distinct().OrderBy(PortalOrder))
            {
                Portals.Add(new PortalChoice(code, Loc.Instance["Portal." + code]));
            }

            if (grants.Count > 0 && Session.Profile!.Grants.Any(g => g.PortalCode is null))
            {
                Portals.Add(new PortalChoice(GeneralPortal, Loc.Instance["Portal.GENERAL"]));
            }

            SelectedPortal = Portals.FirstOrDefault(p => p.Code == (ActiveGrant?.PortalCode ?? GeneralPortal)) ?? Portals.FirstOrDefault();
            FillProfiles();
        }
        finally
        {
            _syncingProfiles = false;
        }

        OnPropertyChanged(nameof(HasProfiles));
        OnPropertyChanged(nameof(ActiveProfileText));
    }

    /// <summary>Pseudo-portal for working with the account's general (portal-less) roles, i.e. no active profile.</summary>
    private const string GeneralPortal = "GENERAL";

    private static int PortalOrder(string code) => code switch
    {
        "BRIGADE" => 0, "BATTALION_COMMAND" => 1, "QUARTERMASTER" => 2, "KOTE_OPERATIONS" => 3, "ARMOURER" => 4, "COMPANY" => 5, _ => 9,
    };

    private void FillProfiles()
    {
        Profiles.Clear();
        foreach (var grant in Session.Profile?.Grants.Where(g => g.PortalCode == SelectedPortal?.Code) ?? [])
        {
            Profiles.Add(new ProfileChoice(grant.UserRoleId, grant.RoleName, Session.PathOf(grant.ScopeUnitId)));
        }

        SelectedProfile = Profiles.FirstOrDefault(p => p.UserRoleId == Session.Profile?.ActiveUserRoleId);
    }

    partial void OnSelectedPortalChanged(PortalChoice? value)
    {
        if (_syncingProfiles)
        {
            return;
        }

        _syncingProfiles = true;
        try
        {
            FillProfiles();
        }
        finally
        {
            _syncingProfiles = false;
        }

        if (value?.Code == GeneralPortal)
        {
            if (Session.Profile?.ActiveUserRoleId is not null)
            {
                _ = SwitchProfileAsync(null);
            }

            return;
        }

        // A portal with a single profile is entered at once; with several, the user picks the profile.
        if (Profiles.Count == 1 && Profiles[0].UserRoleId != Session.Profile?.ActiveUserRoleId)
        {
            _ = SwitchProfileAsync(Profiles[0].UserRoleId);
        }
    }

    partial void OnSelectedProfileChanged(ProfileChoice? value)
    {
        if (!_syncingProfiles && value is not null && value.UserRoleId != Session.Profile?.ActiveUserRoleId)
        {
            _ = SwitchProfileAsync(value.UserRoleId);
        }
    }

    /// <summary>
    /// Makes one of the account's own grants the active profile: the API checks the grant belongs to
    /// this user and records the switch; capabilities, navigation and the working unit then follow it.
    /// </summary>
    public async Task SwitchProfileAsync(Guid? userRoleId)
    {
        IsSwitchingUnit = true;
        try
        {
            await _api.SwitchProfileAsync(userRoleId, CancellationToken.None);
            Session.Profile = await _probe.ProfileAsync(CancellationToken.None);
            if (userRoleId is { } chosen)
            {
                _preferences.Current.LastProfileByUser[Session.Username] = chosen;
            }
            else
            {
                _preferences.Current.LastProfileByUser.Remove(Session.Username);
            }

            _preferences.Save();
            var unit = ActiveGrant is { } g ? Session.Units.FirstOrDefault(u => u.Id == g.ScopeUnitId) ?? Session.CurrentUnit : Session.CurrentUnit;
            await ApplyUnitAsync(unit);
            BuildProfiles();
            Feed.Show(new UserMessage(Loc.Instance.Format("Profile.Switched", ActiveProfileText), null, null, MessageSeverity.Info));
            await Navigator.NavigateAsync(PageKey.Workspace, addToHistory: false);
        }
        catch (ApiException ex)
        {
            Feed.Show(UserMessage.From(ex));
            BuildProfiles();
        }
        finally
        {
            IsSwitchingUnit = false;
        }
    }

    [RelayCommand]
    private void OpenChangePassword()
    {
        ChangePassword.Reset(mandatory: false);
        Mode = ShellMode.ChangePassword;
    }

    [RelayCommand]
    private void CancelChangePassword()
    {
        if (!ChangePassword.IsMandatory)
        {
            Mode = ShellMode.Workspace;
        }
    }

    [RelayCommand]
    private async Task SignOutAsync()
    {
        await SignOutQuietlyAsync();
        EndSession(expired: false);
    }

    private async Task SignOutQuietlyAsync()
    {
        try
        {
            if (_apiSession.HasToken)
            {
                await _api.SignOutAsync(CancellationToken.None);
            }
        }
        catch (ApiException)
        {
            // The session ends locally regardless; the server's idle timeout ends it there.
        }

        _apiSession.Clear();
    }

    private void EndSession(bool expired)
    {
        if (Mode is ShellMode.SignIn or ShellMode.Setup or ShellMode.Connecting)
        {
            return;
        }

        _apiSession.Clear();
        Navigator.Reset();
        Session.End();
        Sections.Clear();
        Portals.Clear();
        Profiles.Clear();
        OnPropertyChanged(nameof(HasProfiles));
        Feed.Current = null;
        Feed.Activity.Clear();
        SignIn.Reset();
        if (expired)
        {
            SignIn.Notice = new UserMessage(Loc.Instance["Error.Session.Title"], Loc.Instance["Error.Session.Why"], Loc.Instance["Error.Session.Next"], MessageSeverity.Warning);
        }

        Mode = ShellMode.SignIn;
    }

    private void OnLanguageChanged()
    {
        foreach (var entry in Sections.SelectMany(s => s.Entries))
        {
            entry.Refresh();
        }

        var sections = Sections.ToList();
        Sections.Clear();
        foreach (var s in sections)
        {
            Sections.Add(s);
        }

        Navigator.Current?.OnLanguageChanged();
        OnPropertyChanged(nameof(UnitPath));
        if (Mode == ShellMode.Workspace)
        {
            BuildProfiles();
        }
    }
}

/// <summary>A portal the account holds at least one profile in.</summary>
public sealed record PortalChoice(string Code, string Name);

/// <summary>One of the account's own profile grants: role and the unit it applies to.</summary>
public sealed record ProfileChoice(Guid UserRoleId, string RoleName, string ScopePath)
{
    public string Display => $"{RoleName} — {ScopePath}";
}

/// <summary>A unit in the unit picker, indented by its depth in the hierarchy.</summary>
public sealed record UnitChoice(UnitListItem Unit, string Path, int Depth, bool IsCurrent)
{
    public double Indent => Depth * 16;

    public string Name => Unit.ShortName is { Length: > 0 } s ? $"{Unit.Name} ({s})" : Unit.Name;
}
