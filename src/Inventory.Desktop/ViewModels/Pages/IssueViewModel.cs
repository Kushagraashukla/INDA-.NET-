using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

/// <summary>Stock available to issue from the chosen store: one serial, or an item/lot with its free quantity.</summary>
public sealed partial class AvailableStock(Guid itemTypeId, string item, string code, Guid? serializedItemId, string? serial, Guid? lotId, string? lot, int available) : ObservableObject
{
    public Guid ItemTypeId { get; } = itemTypeId;

    public string Item { get; } = item;

    public string Code { get; } = code;

    public Guid? SerializedItemId { get; } = serializedItemId;

    public string? Serial { get; } = serial;

    public Guid? LotId { get; } = lotId;

    public string? Lot { get; } = lot;

    public int Available { get; } = available;

    public bool IsSerialized => SerializedItemId is not null;

    public string Identity => Serial ?? (Lot is null ? "—" : Localization.Loc.Instance.Format("Receive.Review.Lot", Lot));

    /// <summary>Serialized: tick to issue.</summary>
    [ObservableProperty]
    public partial bool Selected { get; set; }

    /// <summary>Quantity items: how many to issue (blank = none).</summary>
    [ObservableProperty]
    public partial string? IssueQuantity { get; set; }

    public int? Chosen => IsSerialized ? (Selected ? 1 : null)
        : int.TryParse(IssueQuantity?.Trim(), out var q) && q > 0 ? q : null;
}

/// <summary>
/// Issue equipment to a person on an assignment (the API creates the assignment and its issue
/// document; this client then submits it). Only stock that is in the store and not already
/// assigned can be chosen. Team issues need a team list the API does not provide yet (gap G-04).
/// </summary>
public sealed partial class IssueViewModel(PageContext context) : WorkflowViewModel(context)
{
    private List<AvailableStock> _available = [];

    public override string TitleKey => "Nav.Issue";

    public override string GroupKey => "Nav.Group.Stock";

    public override string? SubtitleKey => "Issue.Subtitle";

    public IReadOnlyList<StoreListItem> Stores => Reference.Stores.Where(s => s.IsActive).ToList();

    public IReadOnlyList<PersonListItem> People => Reference.People.Where(p => p.StatusCode == "ACTIVE").ToList();

    public ObservableCollection<AvailableStock> Available { get; } = [];

    public bool CanPickPeople => Session.Can(Capability.PersonnelView);

    [ObservableProperty]
    public partial StoreListItem? FromStore { get; set; }

    [ObservableProperty]
    public partial PersonListItem? Person { get; set; }

    /// <summary>Issue to a team instead of one person (the API then requires a responsible person).</summary>
    [ObservableProperty]
    public partial bool IssueToTeam { get; set; }

    public ObservableCollection<TeamListItem> Teams { get; } = [];

    [ObservableProperty]
    public partial TeamListItem? Team { get; set; }

    [ObservableProperty]
    public partial PersonListItem? ResponsiblePerson { get; set; }

    private string HolderName => IssueToTeam ? Team?.Name ?? "—" : Person?.FullName ?? "—";

    [ObservableProperty]
    public partial DateTime? StartDate { get; set; } = DateTime.Today;

    [ObservableProperty]
    public partial DateTime? ExpectedEndDate { get; set; }

    [ObservableProperty]
    public partial string? AuthorizationReference { get; set; }

    [ObservableProperty]
    public partial string? StockSearch { get; set; }

    [ObservableProperty]
    public partial bool IsLoadingStock { get; set; }

    /// <summary>Pre-selects a person (e.g. "issue replacement" after a return).</summary>
    public override Task OnNavigatedToAsync(object? parameter, CancellationToken ct)
    {
        if (parameter is Guid personId)
        {
            Person = People.FirstOrDefault(p => p.Id == personId);
        }

        FromStore ??= Stores.Count == 1 ? Stores[0] : null;
        return LoadTeamsThenBaseAsync(parameter, ct);
    }

    private async Task LoadTeamsThenBaseAsync(object? parameter, CancellationToken ct)
    {
        Teams.Clear();
        if (CanPickPeople)
        {
            try
            {
                foreach (var team in (await Api.TeamsAsync(UnitId, ct)).Where(t => t.IsActive))
                {
                    Teams.Add(team);
                }
            }
            catch (ApiException ex) when (ex.Kind == ApiErrorKind.Forbidden)
            {
                // teams not readable: issue to persons only
            }
        }

        await base.OnNavigatedToAsync(parameter, ct);
    }

    partial void OnFromStoreChanged(StoreListItem? value) => _ = LoadStockAsync();

    partial void OnStockSearchChanged(string? value) => ApplyStockFilter();

    private async Task LoadStockAsync()
    {
        _available = [];
        Available.Clear();
        if (FromStore is null)
        {
            return;
        }

        IsLoadingStock = true;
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
        IsLoadingStock = false;
        ApplyStockFilter();
    }

    private void ApplyStockFilter()
    {
        var term = StockSearch?.Trim();
        Available.Clear();
        foreach (var a in _available.Where(a => string.IsNullOrEmpty(term) || a.Item.Contains(term, StringComparison.OrdinalIgnoreCase)
            || a.Code.Contains(term, StringComparison.OrdinalIgnoreCase) || (a.Serial?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false)))
        {
            Available.Add(a);
        }
    }

    private IEnumerable<AvailableStock> Chosen => _available.Where(a => a.Chosen is not null);

    protected override void Validate()
    {
        if (IssueToTeam)
        {
            if (Team is null)
            {
                Problems.Add(L["Issue.Problem.Team"]);
            }

            if (ResponsiblePerson is null)
            {
                Problems.Add(L["Issue.Problem.Responsible"]);
            }
        }
        else if (Person is null)
        {
            Problems.Add(L["Issue.Problem.Person"]);
        }

        if (FromStore is null)
        {
            Problems.Add(L["Issue.Problem.Store"]);
        }

        if (string.IsNullOrWhiteSpace(AuthorizationReference))
        {
            Problems.Add(L["Issue.Problem.Authority"]);
        }

        if (string.IsNullOrWhiteSpace(SourceReference))
        {
            Problems.Add(L["Issue.Problem.Source"]);
        }

        if (StartDate is null)
        {
            Problems.Add(L["Issue.Problem.Start"]);
        }
        else if (ExpectedEndDate is { } end && end.Date < StartDate.Value.Date)
        {
            Problems.Add(L["Issue.Problem.End"]);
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
        ReviewHeadline = L.Format("Issue.Review.Headline", Chosen.Sum(a => a.Chosen!.Value), HolderName);
        ReviewConsequence = L[IssueToTeam ? "Issue.Review.Consequence.Team" : "Issue.Review.Consequence"];
        if (IssueToTeam)
        {
            Fact("Issue.Field.Team", $"{Team!.Name} ({Team.TeamCode})");
            Fact("Issue.Field.Responsible", $"{ResponsiblePerson!.FullName} ({ResponsiblePerson.PersonnelNumber})");
        }
        else
        {
            Fact("Issue.Field.Person", $"{Person!.FullName} ({Person.PersonnelNumber})");
        }
        Fact("Issue.Field.Store", FromStore!.Name);
        Fact("Issue.Field.Start", StartDate?.ToString("dd MMM yyyy", L.Culture));
        Fact("Issue.Field.End", ExpectedEndDate?.ToString("dd MMM yyyy", L.Culture) ?? L["Issue.NoEnd"]);
        Fact("Workflow.Field.When", EffectiveText);
        Fact("Issue.Field.Authorization", AuthorizationReference);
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
            var created = await Api.IssueAsync(
                new IssueOnAssignment(UnitId, FromStore!.Id, IssueToTeam ? null : Person!.Id, IssueToTeam ? Team!.Id : null, EffectiveAtUtc()!.Value, DateOnly.FromDateTime(StartDate!.Value), lines,
                    ExpectedEndDate is { } e ? DateOnly.FromDateTime(e) : null, ResponsiblePersonId: IssueToTeam ? ResponsiblePerson!.Id : null, AuthorizationReference: Trim(AuthorizationReference),
                    SourceReference: Trim(SourceReference), Remarks: Trim(Remarks)),
                ct,
                KeyFor("issue"));
            PendingDraft = new DocumentCreated(created.IssueDocumentId, created.DocumentNumber);
        }

        await SubmitDraftAsync("Kind.ISSUE", ct);
    }

    protected override void ResetForm()
    {
        Person = null;
        Team = null;
        ResponsiblePerson = null;
        ExpectedEndDate = null;
        AuthorizationReference = SourceReference = Remarks = StockSearch = null;
        _ = LoadStockAsync();
    }

    private static string? Trim(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
