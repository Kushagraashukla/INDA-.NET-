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
            var last = _preferences.Current.LastUnitByUser.TryGetValue(Session.Username, out var id) ? id : (Guid?)null;
            var initial = CapabilityProbe.ChooseInitialUnit(Session.Profile, Session.Units, last);
            await ApplyUnitAsync(initial);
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
            PageKey.Demand => PageKey.Demands, PageKey.Person => PageKey.Personnel,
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
            await Navigator.NavigateAsync(current switch { PageKey.DocumentDetail => PageKey.Transactions, PageKey.Inspection => PageKey.Inspections, PageKey.StockCount => PageKey.Reconciliation, PageKey.Demand => PageKey.Demands, PageKey.Person => PageKey.Personnel, _ => current }, addToHistory: false);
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
    }
}

/// <summary>A unit in the unit picker, indented by its depth in the hierarchy.</summary>
public sealed record UnitChoice(UnitListItem Unit, string Path, int Depth, bool IsCurrent)
{
    public double Indent => Depth * 16;

    public string Name => Unit.ShortName is { Length: > 0 } s ? $"{Unit.Name} ({s})" : Unit.Name;
}
