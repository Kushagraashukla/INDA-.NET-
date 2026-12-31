using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

/// <summary>
/// Dispatch stock to another store (a transfer sent <c>IN_TRANSIT</c>): the stock stays on the
/// sending store's books, with its owner and custodian, until the receiving store records a receipt
/// against this dispatch. Opened from an approved demand, the posted dispatch is linked to it.
/// </summary>
public sealed partial class DispatchViewModel(PageContext context) : WorkflowViewModel(context)
{
    private List<AvailableStock> _available = [];
    private Guid? _demandId;

    public override string TitleKey => "Nav.Dispatch";

    public override string GroupKey => "Nav.Group.Demands";

    public override string? SubtitleKey => "Dispatch.Subtitle";

    public IReadOnlyList<StoreListItem> FromStores => Reference.Stores.Where(s => s.IsActive).ToList();

    public IReadOnlyList<StoreListItem> ToStores => Reference.Stores.Where(s => s.IsActive && s.Id != FromStore?.Id).ToList();

    public ObservableCollection<AvailableStock> Available { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ToStores))]
    public partial StoreListItem? FromStore { get; set; }

    [ObservableProperty]
    public partial StoreListItem? ToStore { get; set; }

    [ObservableProperty]
    public partial string? AuthorityReference { get; set; }

    /// <summary>Demand this dispatch serves, when opened from a demand.</summary>
    [ObservableProperty]
    public partial string? DemandNumber { get; set; }

    public override async Task OnNavigatedToAsync(object? parameter, CancellationToken ct)
    {
        FromStore ??= FromStores.Count == 1 ? FromStores[0] : null;
        if (parameter is Guid demandId)
        {
            _demandId = demandId;
            try
            {
                var demand = await Api.DemandAsync(demandId, ct);
                DemandNumber = demand.Demand.DemandNumber;
                AuthorityReference ??= demand.Demand.DemandNumber;
            }
            catch (ApiException ex)
            {
                ActionMessage = UserMessage.From(ex, UnitName);
            }
        }

        await base.OnNavigatedToAsync(parameter, ct);
    }

    partial void OnFromStoreChanged(StoreListItem? value) => _ = LoadStockAsync();

    private async Task LoadStockAsync()
    {
        _available = [];
        Available.Clear();
        if (FromStore is null)
        {
            return;
        }

        await RunActionAsync(async () =>
        {
            var holdings = await Api.StoreHoldingsAsync(FromStore.Id, CancellationToken.None);
            _available = holdings
                .Where(h => h.PresenceCode == "IN_STORE" && h.AssignedPersonId is null && h.AssignedTeamId is null && h.Quantity > 0)
                .GroupBy(h => (h.ItemTypeId, h.ItemCode, h.Nomenclature, h.SerializedItemId, h.SerialNumber, h.LotId, h.LotNumber))
                .Select(g => new AvailableStock(g.Key.ItemTypeId, g.Key.Nomenclature, g.Key.ItemCode, g.Key.SerializedItemId, g.Key.SerialNumber, g.Key.LotId, g.Key.LotNumber, g.Sum(h => h.Quantity)))
                .OrderBy(a => a.Item, StringComparer.CurrentCultureIgnoreCase).ThenBy(a => a.Serial ?? a.Lot, StringComparer.OrdinalIgnoreCase)
                .ToList();
        });
        foreach (var a in _available)
        {
            Available.Add(a);
        }
    }

    private IEnumerable<AvailableStock> Chosen => _available.Where(a => a.Chosen is not null);

    protected override void Validate()
    {
        if (FromStore is null)
        {
            Problems.Add(L["Dispatch.Problem.From"]);
        }

        if (ToStore is null)
        {
            Problems.Add(L["Dispatch.Problem.To"]);
        }

        EffectiveAtUtc();
        foreach (var a in _available.Where(a => !a.IsSerialized && !string.IsNullOrWhiteSpace(a.IssueQuantity)))
        {
            if (a.Chosen is not { } q)
            {
                Problems.Add(L.Format("Issue.Problem.Quantity", a.Item));
            }
            else if (q > a.Available)
            {
                Problems.Add(L.Format("Issue.Problem.TooMany", a.Item, a.Available));
            }
        }

        if (!Chosen.Any())
        {
            Problems.Add(L["Issue.Problem.Nothing"]);
        }
    }

    protected override void BuildReview()
    {
        ReviewHeadline = L.Format("Dispatch.Review.Headline", Chosen.Sum(a => a.Chosen!.Value), ToStore!.Name);
        ReviewConsequence = L["Dispatch.Review.Consequence"];
        Fact("Dispatch.Field.From", FromStore!.Name);
        Fact("Dispatch.Field.To", ToStore.Name);
        Fact("Dispatch.Field.Demand", DemandNumber);
        Fact("Issue.Field.Authorization", AuthorityReference);
        Fact("Workflow.Field.When", EffectiveText);
        foreach (var a in Chosen)
        {
            ReviewFacts.Add(new ReviewFact($"{a.Item} ({a.Code})", a.IsSerialized ? L.Format("Issue.Review.Serial", a.Serial) : L.Format("Receive.Review.Quantity", a.Chosen)));
        }
    }

    protected override async Task SubmitCoreAsync(CancellationToken ct)
    {
        if (PendingDraft is null)
        {
            var lines = Chosen.Select(a => new DocumentLineInput(a.ItemTypeId, a.Chosen!.Value, a.SerializedItemId, a.LotId)).ToList();
            PendingDraft = await Api.CreateDocumentAsync(
                new CreateDocument("TRANSFER", FromStore!.UnitId, EffectiveAtUtc()!.Value, lines, FromStore.Id, ToStore!.Id, PresenceCode: "IN_TRANSIT",
                    SourceReference: Trim(SourceReference), AuthorityReference: Trim(AuthorityReference), Remarks: Trim(Remarks)),
                ct,
                KeyFor("dispatch"));
        }

        await SubmitDraftAsync("Kind.DISPATCH", ct);
        if (_demandId is { } demandId && ResultStatus == "POSTED")
        {
            await Api.LinkDispatchAsync(demandId, PendingDraft.DocumentId, ct);
            ResultDetail = L.Format("Dispatch.Done.Linked", DemandNumber);
        }
    }

    protected override void ResetForm()
    {
        ToStore = null;
        AuthorityReference = SourceReference = Remarks = null;
        _demandId = null;
        DemandNumber = null;
        _ = LoadStockAsync();
    }

    private static string? Trim(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed record IncomingRow(WorkTask Task, string Since)
{
    public string Number => Task.Reference;
}

/// <summary>
/// Dispatches in transit to stores this user records for. Receiving one creates a receipt whose lines
/// are exactly the dispatched lines; the receiving user acknowledges what arrived, then sends it. If
/// what arrived differs, nothing is received here: the dispatch stays in transit (the procedure for
/// differences is not defined in this phase).
/// </summary>
public sealed partial class IncomingDispatchesViewModel(PageContext context) : PageViewModel(context)
{
    private string _attempt = Guid.NewGuid().ToString("N");
    private bool _acknowledgedOnServer;

    public override string TitleKey => "Nav.IncomingDispatches";

    public override string GroupKey => "Nav.Group.Demands";

    public override string? SubtitleKey => "Incoming.Subtitle";

    public ObservableCollection<IncomingRow> Incoming { get; } = [];

    public ObservableCollection<ReviewFact> Lines { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    public partial IncomingRow? Selected { get; set; }

    [ObservableProperty]
    public partial DocumentDetail? Dispatch { get; set; }

    /// <summary>Draft receipt created for the selected dispatch.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReceipt))]
    public partial DocumentCreated? Receipt { get; set; }

    [ObservableProperty]
    public partial bool Acknowledged { get; set; }

    public bool HasSelection => Selected is not null;

    public bool HasReceipt => Receipt is not null;

    public string DispatchFacts => Dispatch is null ? string.Empty
        : L.Format("Incoming.Facts", Reference.StoreName(Dispatch.Document.FromStoreId), Reference.StoreName(Dispatch.Document.ToStoreId), Dispatch.AuthorityReference ?? "—");

    private Guid? _focusId;

    /// <summary>Opened from "Your pending work" with the record id: that record is selected so the person lands on the work, not on a list.</summary>
    public override Task OnNavigatedToAsync(object? parameter, CancellationToken ct)
    {
        _focusId = parameter as Guid?;
        return base.OnNavigatedToAsync(parameter, ct);
    }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var tasks = await Api.TasksAsync(ct);
        Incoming.Clear();
        foreach (var t in tasks.Where(t => t.Kind == "DISPATCH"))
        {
            Incoming.Add(new IncomingRow(t, t.Since.ToLocalTime().ToString("dd MMM yyyy, HHmm' Hrs'", L.Culture)));
        }

        Selected = _focusId is { } focus ? Incoming.FirstOrDefault(i => i.Task.SubjectId == focus) : null;
        _focusId = null;
        return Incoming.Count > 0;
    }

    partial void OnSelectedChanged(IncomingRow? value)
    {
        Dispatch = null;
        Receipt = null;
        Acknowledged = false;
        _acknowledgedOnServer = false;
        Lines.Clear();
        if (value is not null)
        {
            _ = LoadDispatchAsync(value.Task.SubjectId);
        }
    }

    private async Task LoadDispatchAsync(Guid id)
    {
        await Reference.SerialsAsync(CancellationToken.None);
        await RunActionAsync(async () =>
        {
            Dispatch = await Api.DocumentAsync(id, CancellationToken.None);
            foreach (var line in Dispatch.Lines)
            {
                Lines.Add(new ReviewFact(Reference.ItemName(line.ItemTypeId),
                    line.SerializedItemId is { } s ? L.Format("Issue.Review.Serial", Reference.SerialName(s)) : L.Format("Receive.Review.Quantity", line.Quantity)));
            }

            OnPropertyChanged(nameof(DispatchFacts));
        });
    }

    /// <summary>Creates the draft receipt (lines fixed to the dispatch).</summary>
    [RelayCommand]
    private async Task StartReceiptAsync(CancellationToken ct)
    {
        if (Selected is null)
        {
            return;
        }

        await RunActionAsync(async () =>
            Receipt = await Api.CreateDispatchReceiptAsync(new CreateDispatchReceipt(Selected.Task.SubjectId, DateTime.UtcNow.AddMinutes(-1)), ct, $"{_attempt}:receipt"));
    }

    /// <summary>Records the acknowledgement and sends the receipt (posted at once or for approval, per the rules).</summary>
    [RelayCommand]
    private async Task ReceiveAsync(CancellationToken ct)
    {
        if (Receipt is null)
        {
            return;
        }

        if (!Acknowledged)
        {
            ActionMessage = UserMessage.Validation(L["Incoming.Problem.Acknowledge"]);
            return;
        }

        if (!await Dialogs.ConfirmAsync(new ConfirmRequest(L["Incoming.Confirm.Title"], L.Format("Incoming.Confirm.Message", Selected!.Number), L["Incoming.Confirm.Button"],
                Consequence: L["Incoming.Confirm.Consequence"])))
        {
            return;
        }

        SubmissionResult? result = null;
        if (await RunActionAsync(async () =>
            {
                if (!_acknowledgedOnServer)
                {
                    await Api.AcknowledgeReceiptAsync(Receipt.DocumentId, ct);
                    _acknowledgedOnServer = true; // a retry after a failed send does not acknowledge twice
                }

                result = await Api.SubmitDocumentAsync(Receipt.DocumentId, ct, $"{_attempt}:submit");
            }))
        {
            var key = result!.StatusCode == "POSTED" ? "Incoming.Done.Posted" : "Incoming.Done.Waiting";
            Announce(UserMessage.Success(L.Format(key, Receipt.DocumentNumber, Selected.Number)), L.Format(key, Receipt.DocumentNumber, Selected.Number), Receipt.DocumentNumber);
            _attempt = Guid.NewGuid().ToString("N");
            await NavigateAsync(PageKey.DocumentDetail, Receipt.DocumentId);
        }
    }
}
