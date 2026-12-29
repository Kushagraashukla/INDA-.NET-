using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

/// <summary>A recorded count against the book quantity the API captured when the count was entered.</summary>
public sealed record LotChoice(Guid Id, string Number);

/// <summary>A recorded count against the book quantity the API captured when the count was entered (masked during an open blind count).</summary>
public sealed record CountRow(string Item, string Identity, int Book, int Counted, string? Remarks, bool BookHidden = false)
{
    public int Difference => BookHidden ? 0 : Counted - Book;

    public bool Matches => BookHidden || Difference == 0;

    public string BookText => BookHidden ? "—" : Book.ToString(CultureInfo.InvariantCulture);

    public string DifferenceText => BookHidden
        ? Localization.Loc.Instance["StockCount.Hidden"]
        : Difference switch
        {
            < 0 => Localization.Loc.Instance.Format("Reconciliation.Fewer", -Difference),
            > 0 => Localization.Loc.Instance.Format("Reconciliation.More", Difference),
            _ => Localization.Loc.Instance["StockCount.Matches"],
        };
}

/// <summary>
/// A stock check (verification): start it for a store, record what is physically counted item by
/// item, see each count beside the book quantity, then complete it — the API turns every difference
/// into an item that needs checking (discrepancy), which is resolved through the approval workflow.
/// </summary>
public sealed partial class StockCountViewModel(PageContext context) : PageViewModel(context)
{
    private string _attempt = Guid.NewGuid().ToString("N");
    private Guid? _id;

    public override string TitleKey => "StockCount.Title";

    public override string GroupKey => "Nav.Group.Approvals";

    public override string? SubtitleKey => "StockCount.Subtitle";

    public IReadOnlyList<StoreListItem> Stores => Reference.Stores;

    public IReadOnlyList<ItemTypeListItem> Items => Reference.ItemTypes.Where(i => i.IsActive).OrderBy(i => i.Nomenclature, StringComparer.CurrentCultureIgnoreCase).ToList();

    public ObservableCollection<SerialInfo> Serials { get; } = [];

    public ObservableCollection<CountRow> Counts { get; } = [];

    public ObservableCollection<DiscrepancyListItem> RaisedCases { get; } = [];

    /// <summary>Lots of the chosen item present in the store's holdings (lot-tracked items are counted per lot).</summary>
    public ObservableCollection<LotChoice> Lots { get; } = [];

    [ObservableProperty]
    public partial LotChoice? Lot { get; set; }

    public bool IsLotTracked => Item?.IsLotTracked == true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStarted), nameof(IsOpen), nameof(IsBlindOpen), nameof(ShowBookColumns), nameof(HasRaisedCases))]
    public partial VerificationDetail? Detail { get; set; }

    [ObservableProperty]
    public partial StoreListItem? Store { get; set; }

    [ObservableProperty]
    public partial string? SourceReference { get; set; }

    [ObservableProperty]
    public partial bool IsAnnual { get; set; }

    [ObservableProperty]
    public partial bool IsBlindCount { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSerialized), nameof(IsLotTracked))]
    public partial ItemTypeListItem? Item { get; set; }

    [ObservableProperty]
    public partial SerialInfo? Serial { get; set; }

    [ObservableProperty]
    public partial string? CountedQuantity { get; set; }

    [ObservableProperty]
    public partial string? CountRemarks { get; set; }

    [ObservableProperty]
    public partial string? FormError { get; set; }

    [ObservableProperty]
    public partial string Summary { get; set; } = string.Empty;

    public bool IsStarted => Detail is not null;

    public bool IsOpen => Detail?.Verification.StatusCode == "OPEN";

    public bool IsBlindOpen => IsOpen && Detail?.IsBlindCount == true;

    public bool ShowBookColumns => !IsBlindOpen;

    public bool HasRaisedCases => RaisedCases.Count > 0;

    public bool IsSerialized => Item?.TrackingModeCode == "SERIALIZED";

    public string Number => Detail?.Verification.VerificationNumber ?? string.Empty;

    public override Task OnNavigatedToAsync(object? parameter, CancellationToken ct)
    {
        _id = parameter as Guid?;
        return base.OnNavigatedToAsync(parameter, ct);
    }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        Store ??= Stores.FirstOrDefault(s => s.UnitId == UnitId) ?? Stores.FirstOrDefault();
        if (_id is { } id)
        {
            await ReloadAsync(id, ct);
        }

        return true;
    }

    partial void OnItemChanged(ItemTypeListItem? value) => _ = LoadSerialsAsync(value);

    private async Task LoadSerialsAsync(ItemTypeListItem? item)
    {
        Serials.Clear();
        Serial = null;
        Lots.Clear();
        Lot = null;
        if (item?.IsLotTracked == true && Store is not null)
        {
            try
            {
                foreach (var h in (await Api.StoreHoldingsAsync(Store.Id, CancellationToken.None)).Where(h => h.ItemTypeId == item.Id && h.LotId is not null).DistinctBy(h => h.LotId))
                {
                    Lots.Add(new LotChoice(h.LotId!.Value, h.LotNumber ?? ReferenceData.Short(h.LotId.Value)));
                }
            }
            catch (ApiException ex)
            {
                ActionMessage = UserMessage.From(ex, UnitName);
            }
        }

        if (item?.TrackingModeCode != "SERIALIZED")
        {
            return;
        }

        foreach (var s in (await Reference.SerialsAsync(CancellationToken.None)).Values.Where(s => s.ItemTypeId == item.Id).OrderBy(s => s.Serial, StringComparer.OrdinalIgnoreCase))
        {
            Serials.Add(s);
        }
    }

    private async Task ReloadAsync(Guid id, CancellationToken ct)
    {
        Detail = await Api.VerificationAsync(id, ct);
        var serials = await Reference.SerialsAsync(ct);
        Counts.Clear();
        foreach (var c in Detail.Counts)
        {
            var identity = c.SerializedItemId is { } s ? serials.TryGetValue(s, out var info) ? info.Serial : ReferenceData.Short(s) : "—";
            Counts.Add(new CountRow(Reference.ItemName(c.ItemTypeId), identity, c.BookQuantity, c.CountedQuantity, c.Remarks, c.BookHidden));
        }

        RaisedCases.Clear();
        foreach (var d in Detail.Discrepancies ?? [])
        {
            RaisedCases.Add(d);
        }

        Summary = IsBlindOpen
            ? L.Format("StockCount.Summary.Blind", Counts.Count)
            : L.Format("StockCount.Summary", Counts.Count, Counts.Count(c => !c.Matches));
        OnPropertyChanged(nameof(Number));
        OnPropertyChanged(nameof(HasRaisedCases));
        OnPropertyChanged(nameof(IsBlindOpen));
        OnPropertyChanged(nameof(ShowBookColumns));
    }

    [RelayCommand]
    private async Task StartAsync(CancellationToken ct)
    {
        if (Store is null)
        {
            FormError = L["StockCount.Problem.Store"];
            return;
        }

        FormError = null;
        IdResponse? created = null;
        if (await RunActionAsync(async () => created = await Api.StartVerificationAsync(
                new VerificationRequest(UnitId, Store.Id, DateTime.UtcNow, string.IsNullOrWhiteSpace(SourceReference) ? null : SourceReference.Trim(), null, IsAnnual, IsBlindCount), ct, $"{_attempt}:start")))
        {
            _attempt = Guid.NewGuid().ToString("N");
            _id = created!.Id;
            await ReloadAsync(created.Id, ct);
            Announce(UserMessage.Success(L.Format("StockCount.Started", Number)), L.Format("StockCount.Started", Number), Number);
        }
    }

    [RelayCommand]
    private async Task PrintCountSheetAsync(CancellationToken ct)
    {
        if (Detail is null)
        {
            return;
        }

        DownloadedFile? file = null;
        if (await RunActionAsync(async () => file = await Api.VerificationCountSheetAsync(Detail.Verification.Id, IsBlindOpen ? true : null, ct)) && file is not null)
        {
            var path = await Dialogs.SaveFileAsync($"CountSheet_{Number.Replace('/', '-')}.html", file.Content);
            if (path is not null)
            {
                Announce(UserMessage.Success(L.Format("StockCount.SheetSaved", Number), path));
                Dialogs.OpenFile(path);
            }
        }
    }

    [RelayCommand]
    private async Task RecordCountAsync(CancellationToken ct)
    {
        FormError = null;
        if (Item is null)
        {
            FormError = L["Line.Problem.Item"];
            return;
        }

        if (IsSerialized && Serial is null)
        {
            FormError = L["StockCount.Problem.Serial"];
            return;
        }

        if (IsLotTracked && Lot is null)
        {
            FormError = L["StockCount.Problem.Lot"];
            return;
        }

        if (!int.TryParse(CountedQuantity?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var counted) || counted < 0 || (IsSerialized && counted > 1))
        {
            FormError = L[IsSerialized ? "StockCount.Problem.SerialQuantity" : "StockCount.Problem.Quantity"];
            return;
        }

        if (await RunActionAsync(() => Api.RecordCountAsync(Detail!.Verification.Id,
                new CountRequest(Item.Id, Serial?.Id, Lot?.Id, counted, string.IsNullOrWhiteSpace(CountRemarks) ? null : CountRemarks.Trim()), ct, $"{_attempt}:count")))
        {
            _attempt = Guid.NewGuid().ToString("N");
            CountedQuantity = null;
            CountRemarks = null;
            Serial = null;
            await ReloadAsync(Detail!.Verification.Id, ct);
        }
    }

    [RelayCommand]
    private async Task CompleteAsync(CancellationToken ct)
    {
        if (Detail is null)
        {
            return;
        }

        var differences = Counts.Count(c => !c.Matches);
        var message = IsBlindOpen
            ? L.Format("StockCount.Complete.Message.Blind", Number, Counts.Count)
            : L.Format("StockCount.Complete.Message", Number, Counts.Count, differences);
        if (!await Dialogs.ConfirmAsync(new ConfirmRequest(L["StockCount.Complete.Title"], message,
                L["StockCount.Complete.Confirm"], Consequence: L["StockCount.Complete.Consequence"])))
        {
            return;
        }

        IReadOnlyList<Guid>? discrepancies = null;
        if (await RunActionAsync(async () => discrepancies = await Api.CompleteVerificationAsync(Detail.Verification.Id, ct, $"complete:{Detail.Verification.Id:N}")))
        {
            var text = L.Format("StockCount.Completed", Number, discrepancies!.Count);
            Announce(UserMessage.Success(text), text, Number);
            await ReloadAsync(Detail.Verification.Id, ct);
        }
    }
}
