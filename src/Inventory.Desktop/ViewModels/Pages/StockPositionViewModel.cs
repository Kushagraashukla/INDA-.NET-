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

/// <summary>One holding with its separate facets: owner, store (location), presence, custodian, assignee.</summary>
public sealed record HoldingRow(
    string Identity,
    string Owner,
    string Store,
    string Presence,
    string Custodian,
    string AssignedTo,
    int Quantity);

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

    public bool IsByStore => View == StockLens.ByStore;

    public bool HasStores => Stores.Count > 0;

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        if (Stores.Count == 0)
        {
            // The working unit's own stores first, then those of the units below it.
            foreach (var store in Reference.Stores.Where(s => s.IsActive).OrderBy(s => s.UnitId == UnitId ? 0 : 1).ThenBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase))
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

        var assigned = _holdings.Where(h => h.AssignedPersonId is not null || h.AssignedTeamId is not null).GroupBy(h => h.ItemTypeId).ToDictionary(g => g.Key, g => g.Sum(h => h.Quantity));
        _all = lines.Select(l => new PositionRow(l.ItemTypeId, l.Nomenclature, l.ItemCode, l.TrackingModeCode, l.InStore, l.OutOnDuty, l.AwayForMaintenance, l.Total,
            View == StockLens.ByStore ? assigned.GetValueOrDefault(l.ItemTypeId) : null)).ToList();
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

        foreach (var h in _holdings.Where(h => h.ItemTypeId == value.ItemTypeId).OrderBy(h => h.SerialNumber ?? h.LotNumber, StringComparer.OrdinalIgnoreCase))
        {
            Holdings.Add(new HoldingRow(
                h.SerialNumber ?? h.LotNumber ?? L["Stock.Bulk"],
                Reference.UnitName(h.OwnerUnitId),
                Reference.StoreName(h.StoreId),
                h.PresenceCode,
                h.CustodianPersonId is { } p ? Reference.PersonName(p) : h.CustodianAppointmentId is { } a ? Reference.AppointmentName(a) : "—",
                h.AssignedPersonId is { } ap ? Reference.PersonName(ap) : h.AssignedTeamId is { } t ? L.Format("Stock.Team", ReferenceData.Short(t)) : "—",
                h.Quantity));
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
    private Task ReceiveAsync() => NavigateAsync(PageKey.Receive);

    [RelayCommand]
    private Task IssueAsync() => NavigateAsync(PageKey.Issue);
}
