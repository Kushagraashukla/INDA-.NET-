using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

/// <summary>A line of a receipt: an item and either a quantity, or serial numbers (one per line) for serialized items.</summary>
public sealed partial class ReceiptLine : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSerialized), nameof(IsLotTracked), nameof(IsQuantity), nameof(UnitHint))]
    public partial ItemTypeListItem? Item { get; set; }

    [ObservableProperty]
    public partial string? Quantity { get; set; } = "1";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SerialCount))]
    public partial string? Serials { get; set; }

    [ObservableProperty]
    public partial string? LotNumber { get; set; }

    [ObservableProperty]
    public partial DateTime? LotExpiry { get; set; }

    [ObservableProperty]
    public partial string? Error { get; set; }

    public bool IsSerialized => Item?.TrackingModeCode == "SERIALIZED";

    public bool IsQuantity => Item is not null && !IsSerialized;

    public bool IsLotTracked => Item?.IsLotTracked == true;

    public IReadOnlyList<string> SerialList => (Serials ?? string.Empty)
        .Split(['\r', '\n', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .ToList();

    public int SerialCount => SerialList.Count;

    public string UnitHint => Item is null ? string.Empty : Item.IsControlled ? Localization.Loc.Instance["Receive.ControlledItem"] : string.Empty;

    /// <summary>Serial number → registered serialized-item id (kept across retries of one attempt).</summary>
    public Dictionary<string, Guid> RegisteredSerials { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Guid? CreatedLotId { get; set; }
}

/// <summary>
/// Receive stock into a store (RECEIPT). New serial numbers and lots are registered first, then
/// the receipt is created and submitted; it posts at once or waits for approval according to the
/// approval rules held by the API.
/// </summary>
public sealed partial class ReceiveViewModel(PageContext context) : WorkflowViewModel(context)
{
    public override string TitleKey => "Nav.Receive";

    public override string GroupKey => "Nav.Group.Stock";

    public override string? SubtitleKey => "Receive.Subtitle";

    public IReadOnlyList<ItemTypeListItem> Items => Reference.ItemTypes.Where(i => i.IsActive).OrderBy(i => i.Nomenclature, StringComparer.CurrentCultureIgnoreCase).ToList();

    public IReadOnlyList<StoreListItem> Stores => Reference.Stores.Where(s => s.IsActive).ToList();

    public IReadOnlyList<UnitListItem> Units => Session.Units.Where(u => u.IsActive).ToList();

    public ObservableCollection<ReceiptLine> Lines { get; } = [new ReceiptLine()];

    [ObservableProperty]
    public partial StoreListItem? ToStore { get; set; }

    [ObservableProperty]
    public partial UnitListItem? OwnerUnit { get; set; }

    [ObservableProperty]
    public partial string? AuthorityReference { get; set; }

    /// <summary>Person taking custody; needed only when the receiving store has no custodian appointment (the API says so).</summary>
    [ObservableProperty]
    public partial PersonListItem? Custodian { get; set; }

    public IReadOnlyList<PersonListItem> People => Reference.People.Where(p => p.StatusCode == "ACTIVE").ToList();

    /// <summary>Custody must be named only when the chosen store has no custodian appointment.</summary>
    public bool NeedsCustodian => ToStore is not null && ToStore.CustodianAppointmentId is null;

    partial void OnToStoreChanged(StoreListItem? value) => OnPropertyChanged(nameof(NeedsCustodian));

    public bool HasStores => Stores.Count > 0;

    protected override Task<bool> LoadAsync(CancellationToken ct)
    {
        OwnerUnit ??= Session.CurrentUnit;
        ToStore ??= Stores.Count == 1 ? Stores[0] : null;
        return Task.FromResult(true);
    }

    [RelayCommand]
    private void AddLine() => Lines.Add(new ReceiptLine());

    [RelayCommand]
    private void RemoveLine(ReceiptLine? line)
    {
        if (line is not null && Lines.Count > 1)
        {
            Lines.Remove(line);
        }
    }

    protected override void Validate()
    {
        if (ToStore is null)
        {
            Problems.Add(L["Receive.Problem.Store"]);
        }

        if (OwnerUnit is null)
        {
            Problems.Add(L["Receive.Problem.Owner"]);
        }

        if (string.IsNullOrWhiteSpace(SourceReference))
        {
            Problems.Add(L["Receive.Problem.Source"]);
        }

        if (string.IsNullOrWhiteSpace(AuthorityReference))
        {
            Problems.Add(L["Receive.Problem.Authority"]);
        }

        if (Custodian is null)
        {
            Problems.Add(L["Receive.Problem.Custodian"]);
        }

        EffectiveAtUtc();
        var lineNo = 0;
        foreach (var line in Lines)
        {
            lineNo++;
            line.Error = null;
            if (line.Item is null)
            {
                line.Error = L["Line.Problem.Item"];
            }
            else if (line.IsSerialized && line.SerialCount == 0)
            {
                line.Error = L["Line.Problem.Serials"];
            }
            else if (line.IsSerialized && line.SerialList.Distinct(StringComparer.OrdinalIgnoreCase).Count() != line.SerialCount)
            {
                line.Error = L["Line.Problem.SerialTwice"];
            }
            else if (!line.IsSerialized && ParseQuantity(line.Quantity) is null)
            {
                line.Error = L["Line.Problem.Quantity"];
            }
            else if (line.IsLotTracked && string.IsNullOrWhiteSpace(line.LotNumber))
            {
                line.Error = L["Line.Problem.Lot"];
            }

            if (line.Error is not null)
            {
                Problems.Add(L.Format("Line.Problem.Prefix", lineNo, line.Error));
            }
        }
    }

    protected override void BuildReview()
    {
        var count = Lines.Sum(l => l.IsSerialized ? l.SerialCount : ParseQuantity(l.Quantity) ?? 0);
        ReviewHeadline = L.Format("Receive.Review.Headline", count, ToStore!.Name);
        ReviewConsequence = L["Receive.Review.Consequence"];
        Fact("Receive.Field.Store", ToStore.Name);
        Fact("Receive.Field.Owner", OwnerUnit!.Name);
        Fact("Workflow.Field.When", EffectiveText);
        Fact("Workflow.Field.Source", SourceReference);
        Fact("Receive.Field.Authority", AuthorityReference);
        if (Custodian is not null)
        {
            Fact("Receive.Field.Custodian", $"{Custodian.FullName} ({Custodian.PersonnelNumber})");
        }

        foreach (var line in Lines)
        {
            var what = line.IsSerialized
                ? L.Format("Receive.Review.Serials", line.SerialCount, string.Join(", ", line.SerialList.Take(6)) + (line.SerialCount > 6 ? " …" : string.Empty))
                : L.Format("Receive.Review.Quantity", ParseQuantity(line.Quantity));
            if (line.IsLotTracked)
            {
                what += " · " + L.Format("Receive.Review.Lot", line.LotNumber);
            }

            ReviewFacts.Add(new ReviewFact($"{line.Item!.Nomenclature} ({line.Item.ItemCode})", what));
        }
    }

    protected override async Task SubmitCoreAsync(CancellationToken ct)
    {
        if (PendingDraft is null)
        {
            var inputs = new List<DocumentLineInput>();
            foreach (var line in Lines)
            {
                var item = line.Item!;
                Guid? lotId = null;
                if (line.IsLotTracked)
                {
                    line.CreatedLotId ??= (await Api.CreateLotAsync(
                        new CreateLot(item.Id, line.LotNumber!.Trim(), null, line.LotExpiry is { } e ? DateOnly.FromDateTime(e) : null, null, UnitId), ct, KeyFor($"lot:{item.Id}:{line.LotNumber}"))).Id;
                    lotId = line.CreatedLotId;
                }

                if (line.IsSerialized)
                {
                    foreach (var serial in line.SerialList)
                    {
                        if (!line.RegisteredSerials.ContainsKey(serial))
                        {
                            var created = await Api.RegisterSerializedItemAsync(new SerializedItemRequest(item.Id, serial, null, UnitId), ct, KeyFor($"serial:{item.Id}:{serial}"));
                            line.RegisteredSerials[serial] = created.Id;
                        }

                        inputs.Add(new DocumentLineInput(item.Id, 1, SerializedItemId: line.RegisteredSerials[serial], LotId: lotId));
                    }
                }
                else
                {
                    inputs.Add(new DocumentLineInput(item.Id, ParseQuantity(line.Quantity)!.Value, LotId: lotId));
                }
            }

            Problems.Clear();
            var effectiveAt = EffectiveAtUtc()!.Value;
            PendingDraft = await Api.CreateDocumentAsync(
                new CreateDocument("RECEIPT", UnitId, effectiveAt, inputs, ToStoreId: ToStore!.Id, OwnerUnitId: OwnerUnit!.Id,
                    ToCustodianPersonId: Custodian?.Id, SourceReference: Trim(SourceReference), AuthorityReference: Trim(AuthorityReference), Remarks: Trim(Remarks)),
                ct,
                KeyFor("create"));
        }

        await SubmitDraftAsync("Kind.RECEIPT", ct, Custodian!.Id);
    }

    protected override void ResetForm()
    {
        Lines.Clear();
        Lines.Add(new ReceiptLine());
        SourceReference = AuthorityReference = Remarks = null;
        Custodian = null;
    }

    private static string? Trim(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
