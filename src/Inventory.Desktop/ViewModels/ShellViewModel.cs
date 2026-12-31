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

    /// <summary>Plain sentence shown on hover: what this page is for (falls back to the label).</summary>
    public string Tip => Tips.TryGetValue(Item.Key, out var key) ? Loc.Instance[key] : Label;

    private static readonly Dictionary<PageKey, string> Tips = new()
    {
        [PageKey.Workspace] = "Nav.Tip.Workspace",
        [PageKey.Demands] = "Nav.Tip.Demands",
        [PageKey.HavPortal] = "Nav.Tip.HavPortal",
        [PageKey.IssueDesk] = "Nav.Tip.IssueDesk",
        [PageKey.DutyIndents] = "Nav.Tip.DutyIndents",
        [PageKey.StockPosition] = "Nav.Tip.StockPosition",
        [PageKey.Weapons] = "Nav.Tip.Weapons",
        [PageKey.Receipts] = "Nav.Tip.Receipts",
        [PageKey.ReceiptBoard] = "Nav.Tip.ReceiptBoard",
        [PageKey.Transactions] = "Nav.Tip.Transactions",
        [PageKey.Catalogue] = "Nav.Tip.Catalogue",
        [PageKey.Assignments] = "Nav.Tip.Assignments",
        [PageKey.Inspections] = "Nav.Tip.Inspections",
        [PageKey.Reconciliation] = "Nav.Tip.Reconciliation",
        [PageKey.Receive] = "Nav.Tip.Receive",
        [PageKey.Issue] = "Nav.Tip.Issue",
        [PageKey.Return] = "Nav.Tip.Return",
        [PageKey.Replace] = "Nav.Tip.Replace",
        [PageKey.Personnel] = "Nav.Tip.Personnel",
        [PageKey.Maintenance] = "Nav.Tip.Maintenance",
        [PageKey.ReportDefect] = "Nav.Tip.ReportDefect",
        [PageKey.Handovers] = "Nav.Tip.Handovers",
        [PageKey.Reports] = "Nav.Tip.Reports",
        [PageKey.AuditLog] = "Nav.Tip.AuditLog",
        [PageKey.Organization] = "Nav.Tip.Organization",
        [PageKey.Users] = "Nav.Tip.Users",
        [PageKey.Roles] = "Nav.Tip.Roles",
        [PageKey.Settings] = "Nav.Tip.Settings",
        [PageKey.Backups] = "Nav.Tip.Backups",
        [PageKey.DutyDesk] = "Nav.Tip.DutyDesk",
        [PageKey.DutyVerification] = "Nav.Tip.DutyVerification",
        [PageKey.DutyDayClose] = "Nav.Tip.DutyDayClose",
        [PageKey.Dispatch] = "Nav.Tip.Dispatch",
        [PageKey.IncomingDispatches] = "Nav.Tip.IncomingDispatches",
        [PageKey.MyCharge] = "Nav.Tip.MyCharge",
        [PageKey.AmmunitionPortal] = "Nav.Tip.AmmunitionPortal",
        [PageKey.AmmunitionAccounts] = "Nav.Tip.AmmunitionAccounts",
        [PageKey.Approvals] = "Nav.Tip.Approvals",
        [PageKey.ScanWeapon] = "Nav.Tip.ScanWeapon",
        [PageKey.WeaponRegistrations] = "Nav.Tip.WeaponRegistrations",
    };


    [ObservableProperty]
    public partial bool IsActive { get; set; }

    public void Refresh()
    {
        OnPropertyChanged(nameof(Label));
        OnPropertyChanged(nameof(Tip));
    }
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
    private readonly PhoneScanReceiver _phoneScanner;
    private readonly UsbScanReceiver _cableScanner;
    private readonly ScanSessionService _scans;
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
        ChangePasswordViewModel changePassword,
        PhoneScanReceiver phoneScanner,
        UsbScanReceiver cableScanner,
        ScanSessionService scans)
    {
        _phoneScanner = phoneScanner;
        _cableScanner = cableScanner;
        _scans = scans;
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

    // ---- Left navigation: the havildar gets the roomy, collapsible rail first; other profiles keep the compact one until approved ----
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RailWidth), nameof(ShowRailLabels), nameof(RailToggleGlyph), nameof(RailToggleTip), nameof(RailMarkMargin), nameof(ShowRailHint))]
    public partial bool IsRailCollapsed { get; set; }

    public bool IsRoomyRail => true;

    public bool ShowRailLabels => !(IsRoomyRail && IsRailCollapsed);

    public double RailWidth => !IsRoomyRail ? 264 : IsRailCollapsed ? 76 : 288;

    /// <summary>Comfortable rows; a long menu (many entries) gets slightly tighter rows so more of it fits before it scrolls.</summary>
    public double RailItemHeight => Sections.Sum(x => x.Entries.Count) > 12 ? 38 : 42;

    public double RailFontSize => IsRoomyRail ? 15 : 14;

    public double RailIconSize => IsRoomyRail ? 20 : 16;

    public bool ShowRailHint => ShowRailLabels && !IsRoomyRail;

    public double RailHeadingFont => IsRoomyRail ? 12 : 11;

    public System.Windows.Thickness RailMarkMargin => new(ShowRailLabels ? 20 : 25, 0, 0, 0);

    public double RailGroupGap => IsRoomyRail ? 14 : 4;

    public string RailToggleGlyph => IsRailCollapsed ? "\uE76C" : "\uE76B";

    public string RailToggleTip => Loc.Instance[IsRailCollapsed ? "Rail.Expand" : "Rail.Collapse"];

    [RelayCommand]
    private void ToggleRail() => IsRailCollapsed = !IsRailCollapsed;

    private void RefreshRail()
    {
        foreach (var name in new[] { nameof(IsRoomyRail), nameof(ShowRailLabels), nameof(RailWidth), nameof(RailItemHeight), nameof(RailFontSize), nameof(RailIconSize), nameof(RailGroupGap), nameof(RailHeadingFont), nameof(RailMarkMargin), nameof(ShowRailHint) })
        {
            OnPropertyChanged(name);
        }
    }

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

    /// <summary>Compact date for the header, in the chosen language.</summary>
    public string TodayShort => DateTime.Now.ToString("ddd, dd MMM yyyy", Loc.Instance.Culture);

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
            StartPhoneScanListener();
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

        RefreshRail();
        UpdateActiveEntry();
    }

    private void UpdateActiveEntry()
    {
        var key = Navigator.Current?.Key;
        key = key switch
        {
            PageKey.DocumentDetail => PageKey.Transactions,
            PageKey.Weapon => PageKey.Weapons,
            PageKey.Receipt or PageKey.ReceiptNew or PageKey.ReceiptVoucher => PageKey.Receipts,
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

    /// <summary>
    /// While signed in, the Bluetooth receiver passes on what the paired phone sends. A <c>token|assetId</c> payload goes to the open scan session
    /// (Scan &amp; Issue / Scan &amp; Return); a bare Asset ID just opens that weapon's record.
    /// </summary>
    private void StartPhoneScanListener()
    {
        // The phone reaches the computer either over Bluetooth or over a USB cable; both end in the same handler.
        _phoneScanner.Handler = OnPhonePayload;
        _cableScanner.Handler = OnPhonePayload;
        _cableScanner.CableChanged -= OnCableChanged;
        _cableScanner.CableChanged += OnCableChanged;
        _scans.Opened -= OnScanSessionOpened;
        _scans.Opened += OnScanSessionOpened;
        _ = _phoneScanner.StartAsync();
        _cableScanner.Start();
        _scans.Cable = _cableScanner.Cable;
    }

    private void OnScanSessionOpened(object? sender, ScanSession session)
    {
        var code = _scans.PairingCode(session);
        _ = _phoneScanner.PushAsync(code);
        _cableScanner.Push(code);
    }

    private void OnCableChanged(object? sender, CableState state) =>
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => _scans.Cable = state);

    private void StopPhoneScanListener()
    {
        _phoneScanner.Handler = null;
        _cableScanner.Handler = null;
        _scans.Opened -= OnScanSessionOpened;
        _cableScanner.CableChanged -= OnCableChanged;
        _phoneScanner.Stop();
        _cableScanner.Stop();
        _scans.Cable = CableState.Off;
        _scans.Cancel();
    }

    /// <summary>What the scanner page sends after the phone's own fingerprint sensor matched. It carries no fingerprint data and no identity.</summary>
    internal const string FingerprintOkPayload = "INDA-FP:OK";

    private bool OnPhonePayload(string payload)
    {
        if (payload == FingerprintOkPayload)
        {
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
                Feed.Show(new UserMessage(Loc.Instance["Shell.FingerprintOk"], null, null, MessageSeverity.Success)));
            return true;
        }

        var result = _scans.Submit(payload);
        if (result != ScanSubmitResult.NoSession)
        {
            return result == ScanSubmitResult.Accepted;
        }

        if (!ScanSessionService.IsPlausibleAssetId(payload))
        {
            return false;
        }

        System.Windows.Application.Current?.Dispatcher.BeginInvoke(async () =>
        {
            try
            {
                if (Session.CurrentUnit is { } unit)
                {
                    await OpenScannedWeaponAsync(unit.Id, payload, CancellationToken.None);
                }
            }
            catch (ApiException)
            {
                // The user simply scans again.
            }
        });
        return true;
    }

    private async Task OpenScannedWeaponAsync(Guid unitId, string code, CancellationToken ct)
    {
        var rows = await _api.WeaponsAsync(unitId, code, null, ct);
        var exact = rows.Where(r => string.Equals(r.AssetId, code, StringComparison.OrdinalIgnoreCase) || string.Equals(r.SerialNumber, code, StringComparison.OrdinalIgnoreCase)).ToList();
        if (exact.Count == 1)
        {
            System.Windows.Application.Current?.MainWindow?.Activate();
            await Navigator.NavigateAsync(PageKey.Weapon, exact[0].Id);
        }
        else if (await _api.DutyScannedWeaponAsync(unitId, code, ct) is { } card)
        {
            // Found through the unit's own scope (a company scanning what its battalion holds for it): the full record opens, read from this unit.
            System.Windows.Application.Current?.MainWindow?.Activate();
            await Navigator.NavigateAsync(PageKey.Weapon, card.SerializedItemId);
        }
        else
        {
            await Navigator.NavigateAsync(PageKey.ScanWeapon);
        }
    }

    private async Task SignOutQuietlyAsync()
    {
        StopPhoneScanListener();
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

        StopPhoneScanListener();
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
        OnPropertyChanged(nameof(TodayShort));
        OnPropertyChanged(nameof(RailToggleTip));
    }
}

/// <summary>A unit in the unit picker, indented by its depth in the hierarchy.</summary>
public sealed record UnitChoice(UnitListItem Unit, string Path, int Depth, bool IsCurrent)
{
    public double Indent => Depth * 16;

    public string Name => Unit.ShortName is { Length: > 0 } s ? $"{Unit.Name} ({s})" : Unit.Name;
}
