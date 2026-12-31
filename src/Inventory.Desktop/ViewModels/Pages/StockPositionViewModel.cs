using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

public enum StockLens
{
    /// <summary>Physical location: what is held in (or drawn from) a store.</summary>
    ByStore,

    /// <summary>Ownership: what the working unit owns, wherever it is.</summary>
    ByOwner,
}

/// <summary>Quantities by presence; <see cref="WithPeople"/> = held on assignment by a person or team (null when not known in this view).</summary>
public sealed record PositionRow(Guid ItemTypeId, string Item, string Code, string Tracking, int InStore, int OutOnDuty, int Away, int Total, int? WithPeople)
{
    public string WithPeopleText => WithPeople?.ToString(Localization.Loc.Instance.Culture) ?? "—";
}

/// <summary>What the bulk barcode printing covers.</summary>
public enum LabelScope
{
    SelectedModel,
    Category,
    Everything,
}

public sealed record LabelScopeOption(LabelScope Scope, string Label);

/// <summary>One holding with its separate facets: owner, store (location), presence, custodian, assignee.</summary>
public sealed record HoldingRow(
    string Identity,
    string Owner,
    string Store,
    string Presence,
    string Custodian,
    string AssignedTo,
    int Quantity,
    Guid? WeaponId = null)
{
    public bool IsWeapon => WeaponId is not null;
}

/// <summary>
/// Current stock position from the holdings projection, either by store (where items are kept) or
/// by owning unit (what belongs to the unit). Selecting an item shows each holding with ownership,
/// physical location, custody and assignment kept as distinct facts.
/// </summary>
public sealed partial class StockPositionViewModel(PageContext context) : PageViewModel(context)
{
    private List<PositionRow> _all = [];
    private IReadOnlyList<HoldingView> _holdings = [];

    public override string TitleKey => "Nav.StockPosition";

    public override string GroupKey => "Nav.Group.Stock";

    public override string? SubtitleKey => "Stock.Subtitle";

    public ObservableCollection<StoreListItem> Stores { get; } = [];

    public ObservableCollection<PositionRow> Rows { get; } = [];

    public ObservableCollection<HoldingRow> Holdings { get; } = [];

    [ObservableProperty]
    public partial StockLens View { get; set; } = StockLens.ByStore;

    [ObservableProperty]
    public partial StoreListItem? SelectedStore { get; set; }

    [ObservableProperty]
    public partial string? Search { get; set; }

    [ObservableProperty]
    public partial PositionRow? SelectedRow { get; set; }

    [ObservableProperty]
    public partial string Totals { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool ShowPrint { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCategoryScope))]
    public partial LabelScopeOption? SelectedScope { get; set; }

    [ObservableProperty]
    public partial CategoryListItem? SelectedCategory { get; set; }

    public bool IsCategoryScope => SelectedScope?.Scope == LabelScope.Category;

    public IReadOnlyList<LabelScopeOption> LabelScopes { get; } =
    [
        new(LabelScope.SelectedModel, Localization.Loc.Instance["Stock.Print.Scope.Model"]),
        new(LabelScope.Category, Localization.Loc.Instance["Stock.Print.Scope.Category"]),
        new(LabelScope.Everything, Localization.Loc.Instance["Stock.Print.Scope.All"]),
    ];

    public IReadOnlyList<CategoryListItem> LabelCategories => Reference.Categories.Where(c => c.IsActive).OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

    public bool IsByStore => View == StockLens.ByStore;

    public bool HasStores => Stores.Count > 0;

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        if (Stores.Count == 0)
        {
            // Stock is readable across the whole organization: every store under the top unit(s), the working unit's own first.
            var stores = new List<StoreListItem>();
            foreach (var root in Session.Units.Where(u => u.IsActive && u.ParentUnitId is null))
            {
                var page = await Api.StoresAsync(new ListQuery(Take: 200, UnitId: root.Id, Sort: "storeCode"), ct);
                stores.AddRange(page.Items);
            }

            foreach (var store in stores.Where(s => s.IsActive).OrderBy(s => s.UnitId == UnitId ? 0 : 1).ThenBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                Stores.Add(store);
            }

            OnPropertyChanged(nameof(HasStores));
            SelectedStore ??= Stores.FirstOrDefault();
        }

        IReadOnlyList<StockPositionLine> lines;
        if (View == StockLens.ByStore)
        {
            if (SelectedStore is null)
            {
                _all = [];
                ApplyFilter();
                return false;
            }

            var positionTask = Api.StoreStockPositionAsync(SelectedStore.Id, ct);
            var holdingsTask = Api.StoreHoldingsAsync(SelectedStore.Id, ct);
            lines = await positionTask;
            _holdings = await holdingsTask;
        }
        else
        {
            lines = await Api.OwnedStockPositionAsync(UnitId, ct);
            _holdings = [];
        }

        // Current stock lists only what is available in the store: items that are all issued (to a person, or out on duty) are not shown.
        _all = lines.Where(l => l.InStore > 0).Select(l => new PositionRow(l.ItemTypeId, l.Nomenclature, l.ItemCode, l.TrackingModeCode, l.InStore, l.OutOnDuty, l.AwayForMaintenance, l.Total,
            l.IssuedToPeople)).ToList();
        Totals = L.Format("Stock.Totals", _all.Count, _all.Sum(r => r.InStore), _all.Sum(r => r.OutOnDuty), _all.Sum(r => r.Away))
            + (View == StockLens.ByStore ? " · " + L.Format("Stock.Totals.WithPeople", _all.Sum(r => r.WithPeople ?? 0)) : string.Empty);
        ApplyFilter();
        return _all.Count > 0;
    }

    partial void OnViewChanged(StockLens value)
    {
        OnPropertyChanged(nameof(IsByStore));
        _ = LoadSafelyAsync(CancellationToken.None);
    }

    partial void OnSelectedStoreChanged(StoreListItem? value)
    {
        if (State != ViewState.Loading)
        {
            _ = LoadSafelyAsync(CancellationToken.None);
        }
    }

    partial void OnSearchChanged(string? value) => ApplyFilter();

    partial void OnSelectedRowChanged(PositionRow? value)
    {
        Holdings.Clear();
        if (value is null)
        {
            return;
        }

        foreach (var h in _holdings.Where(h => h.ItemTypeId == value.ItemTypeId && h.PresenceCode == "IN_STORE" && h.AssignedPersonId is null && h.AssignedTeamId is null).OrderBy(h => h.SerialNumber ?? h.LotNumber, StringComparer.OrdinalIgnoreCase))
        {
            Holdings.Add(new HoldingRow(
                h.SerialNumber is null ? h.LotNumber ?? L["Stock.Bulk"] : h.AssetId is null ? h.SerialNumber : $"{h.AssetId} · {h.SerialNumber}",
                Reference.UnitName(h.OwnerUnitId),
                Reference.StoreName(h.StoreId),
                h.PresenceCode,
                h.CustodianPersonId is { } p ? Reference.PersonName(p) : h.CustodianAppointmentId is { } a ? Reference.AppointmentName(a) : "—",
                h.AssignedPersonId is { } ap ? Reference.PersonName(ap) : h.AssignedTeamId is { } t ? L.Format("Stock.Team", ReferenceData.Short(t)) : "—",
                h.Quantity,
                h.SerializedItemId));
        }
    }

    private void ApplyFilter()
    {
        var term = Search?.Trim();
        Rows.Clear();
        foreach (var row in _all.Where(r => string.IsNullOrEmpty(term)
            || r.Item.Contains(term, StringComparison.OrdinalIgnoreCase)
            || r.Code.Contains(term, StringComparison.OrdinalIgnoreCase)))
        {
            Rows.Add(row);
        }
    }

    [RelayCommand]
    private Task OpenWeaponAsync(HoldingRow? row) => row?.WeaponId is { } id ? NavigateAsync(PageKey.Weapon, id) : Task.CompletedTask;

    [RelayCommand]
    private void TogglePrint()
    {
        SelectedScope ??= LabelScopes[0];
        ShowPrint = !ShowPrint;
        ActionMessage = null;
    }

    /// <summary>Labels (barcode with all register details) for one item, from its row in the holdings list.</summary>
    [RelayCommand]
    private async Task PrintHoldingLabelAsync(HoldingRow? row, CancellationToken ct)
    {
        if (row?.WeaponId is not { } id || SelectedRow is not { } model)
        {
            return;
        }

        await PrintAsync(id, [model.ItemTypeId], null, ct);
    }

    [RelayCommand]
    private async Task PrintLabelsAsync(CancellationToken ct)
    {
        switch (SelectedScope?.Scope)
        {
            case LabelScope.SelectedModel:
                if (SelectedRow is not { } row || !string.Equals(row.Tracking, "SERIALIZED", StringComparison.OrdinalIgnoreCase))
                {
                    ActionMessage = UserMessage.Validation(L[SelectedRow is null ? "Stock.Print.NeedModel" : "Stock.Print.NotTracked"]);
                    return;
                }

                await PrintAsync(null, [row.ItemTypeId], null, ct);
                break;
            case LabelScope.Category:
                if (SelectedCategory is not { } category)
                {
                    ActionMessage = UserMessage.Validation(L["Stock.Print.NeedCategory"]);
                    return;
                }

                var ids = CategoryAndChildren(category.Id);
                var types = Reference.ItemTypes.Where(t => t.IsActive && ids.Contains(t.CategoryId) && string.Equals(t.TrackingModeCode, "SERIALIZED", StringComparison.OrdinalIgnoreCase))
                    .Select(t => t.Id).Take(100).ToList();
                if (types.Count == 0)
                {
                    ActionMessage = UserMessage.Validation(L["Stock.Print.NoneInCategory"]);
                    return;
                }

                await PrintAsync(null, types, category.Id, ct);
                break;
            case LabelScope.Everything:
                await PrintAsync(null, [], null, ct);
                break;
        }
    }

    private HashSet<Guid> CategoryAndChildren(Guid root)
    {
        var found = new HashSet<Guid> { root };
        for (var added = true; added;)
        {
            added = false;
            foreach (var c in Reference.Categories.Where(c => c.ParentCategoryId is { } p && found.Contains(p) && !found.Contains(c.Id)))
            {
                found.Add(c.Id);
                added = true;
            }
        }

        return found;
    }

    private async Task PrintAsync(Guid? weaponId, IReadOnlyCollection<Guid> itemTypeIds, Guid? categoryId, CancellationToken ct)
    {
        DownloadedFile? file = null;
        if (await RunActionAsync(async () => file = await Api.WeaponLabelsAsync(UnitId, weaponId, itemTypeIds, categoryId, ct)) && file is not null)
        {
            var path = await Dialogs.SaveFileAsync($"BarcodeLabels_{DateTime.Now:yyyyMMdd_HHmm}.html", file.Content);
            if (path is not null)
            {
                Announce(UserMessage.Success(L["Stock.Print.Saved"], path));
                Dialogs.OpenFile(path);
            }
        }
    }

    [RelayCommand]
    private Task ReceiveAsync() => NavigateAsync(PageKey.Receive);

    [RelayCommand]
    private Task IssueAsync() => NavigateAsync(PageKey.Issue);
}
