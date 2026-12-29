using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

public sealed record AssignmentChoice(AssignmentListItem Assignment, string Holder, string Started, IReadOnlyList<AssignmentListItem>? All = null)
{
    /// <summary>Every assignment the soldier holds when the choice stands for the soldier (the return desk), else just this one.</summary>
    public IReadOnlyList<AssignmentListItem> Assignments => All ?? [Assignment];

    public string Number => Assignments.Count > 1 ? $"{Assignment.AssignmentNumber} +{Assignments.Count - 1}" : Assignment.AssignmentNumber;

    public bool Matches(string term) => Holder.Contains(term, StringComparison.OrdinalIgnoreCase) || Assignments.Any(a => a.AssignmentNumber.Contains(term, StringComparison.OrdinalIgnoreCase));
}

/// <summary>An issued line of the chosen assignment and how much of it is being returned now.</summary>
public sealed partial class ReturnLine(DocumentLineItem issued, string item, string? serial, int outstanding) : ObservableObject
{
    public DocumentLineItem Issued { get; } = issued;

    /// <summary>Still held: issued minus what came back on posted returns (from the API).</summary>
    public int Outstanding { get; } = outstanding;

    public string Item { get; } = item;

    public string? Serial { get; } = serial;

    public bool IsSerialized => Issued.SerializedItemId is not null;

    /// <summary>One tick is enough when only one is held; the quantity box is shown only when more than one of a quantity item is held.</summary>
    public bool UsesTick => IsSerialized || Outstanding <= 1;

    [ObservableProperty]
    public partial bool Selected { get; set; }

    [ObservableProperty]
    public partial string? ReturnQuantity { get; set; }

    [ObservableProperty]
    public partial LookupValueView? Condition { get; set; }

    [ObservableProperty]
    public partial string? LineRemarks { get; set; }

    public int? Chosen => UsesTick ? (Selected ? 1 : null)
        : int.TryParse(ReturnQuantity?.Trim(), out var q) && q > 0 ? q : null;
}

/// <summary>
/// Return equipment against an active assignment: choose the assignment, tick what comes back and
/// its condition, review, and submit. The API checks that no more is returned than was issued.
/// </summary>
public partial class ReturnViewModel(PageContext context) : WorkflowViewModel(context)
{
    private List<AssignmentChoice> _assignments = [];

    public override string TitleKey => "Nav.Return";

    public override string GroupKey => "Nav.Group.Stock";

    public override string? SubtitleKey => "Return.Subtitle";

    /// <summary>Replacement: after the return is recorded, offer to issue the replacement.</summary>
    public virtual bool IsReplacement => false;

    public ObservableCollection<AssignmentChoice> Assignments { get; } = [];

    public ObservableCollection<ReturnLine> Lines { get; } = [];

    public IReadOnlyList<LookupValueView> Conditions => Reference.LookupValues("RETURN_CONDITION");

    [ObservableProperty]
    public partial string? AssignmentSearch { get; set; }

    [ObservableProperty]
    public partial AssignmentChoice? SelectedAssignment { get; set; }

    [ObservableProperty]
    public partial bool IsLoadingLines { get; set; }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var all = new List<AssignmentListItem>();
        var query = new ListQuery(Take: 200, Sort: "startDate", Desc: true, UnitId: UnitId, Status: "ACTIVE");
        while (true)
        {
            var page = await Api.AssignmentsAsync(query, ct);
            all.AddRange(page.Items);
            if (all.Count >= page.Total || page.Items.Count == 0 || all.Count >= 1000)
            {
                break;
            }

            query = query with { Skip = all.Count };
        }

        _assignments = all.Select(a => new AssignmentChoice(a, a.PersonId is { } p ? Reference.PersonName(p) : L.Format("Stock.Team", Services.ReferenceData.Short(a.TeamId ?? Guid.Empty)), a.StartDate.ToString("dd MMM yyyy", L.Culture))).ToList();
        ApplyFilter();
        return _assignments.Count > 0;
    }

    partial void OnAssignmentSearchChanged(string? value) => ApplyFilter();

    private void ApplyFilter()
    {
        var term = AssignmentSearch?.Trim();
        Assignments.Clear();
        foreach (var a in _assignments.Where(a => string.IsNullOrEmpty(term) || a.Number.Contains(term, StringComparison.OrdinalIgnoreCase) || a.Holder.Contains(term, StringComparison.OrdinalIgnoreCase)))
        {
            Assignments.Add(a);
        }
    }

    partial void OnSelectedAssignmentChanged(AssignmentChoice? value) => _ = LoadLinesAsync(value);

    private async Task LoadLinesAsync(AssignmentChoice? choice)
    {
        Lines.Clear();
        if (choice is null)
        {
            return;
        }

        IsLoadingLines = true;
        await RunActionAsync(async () =>
        {
            var detail = await Api.DocumentAsync(choice.Assignment.IssueDocumentId, CancellationToken.None);
            var serviceable = Conditions.FirstOrDefault(c => c.ValueCode == "SERVICEABLE");
            // Serial numbers are read from the issuing store's holdings (the API has no serial lookup by id; gap G-03).
            var serials = new Dictionary<Guid, string>();
            if (detail.Document.FromStoreId is { } storeId)
            {
                foreach (var h in await Api.StoreHoldingsAsync(storeId, CancellationToken.None))
                {
                    if (h.SerializedItemId is { } id && h.SerialNumber is { } number)
                    {
                        serials[id] = number;
                    }
                }
            }

            var outstanding = (await Api.AssignmentLinesAsync(choice.Assignment.Id, CancellationToken.None)).ToDictionary(l => l.LineId, l => l.Outstanding);
            foreach (var line in detail.Lines.OrderBy(l => l.LineNo).Where(l => outstanding.GetValueOrDefault(l.Id, l.Quantity) > 0))
            {
                var serial = line.SerializedItemId is { } s ? serials.GetValueOrDefault(s, Services.ReferenceData.Short(s)) : null;
                Lines.Add(new ReturnLine(line, Reference.ItemName(line.ItemTypeId), serial, outstanding.GetValueOrDefault(line.Id, line.Quantity)) { Condition = serviceable });
            }
        });
        IsLoadingLines = false;
    }

    private IEnumerable<ReturnLine> Chosen => Lines.Where(l => l.Chosen is not null);

    protected override void Validate()
    {
        if (SelectedAssignment is null)
        {
            Problems.Add(L["Return.Problem.Assignment"]);
            return;
        }

        EffectiveAtUtc();
        foreach (var line in Lines.Where(l => !l.UsesTick && !string.IsNullOrWhiteSpace(l.ReturnQuantity)))
        {
            if (line.Chosen is not { } q)
            {
                Problems.Add(L.Format("Issue.Problem.Quantity", line.Item));
            }
            else if (q > line.Outstanding)
            {
                Problems.Add(L.Format("Return.Problem.TooMany", line.Item, line.Outstanding));
            }
        }

        if (!Chosen.Any())
        {
            Problems.Add(L["Return.Problem.Nothing"]);
        }
    }

    protected override void BuildReview()
    {
        ReviewHeadline = L.Format("Return.Review.Headline", Chosen.Sum(l => l.Chosen!.Value), SelectedAssignment!.Holder);
        ReviewConsequence = L["Return.Review.Consequence"];
        Fact("Return.Field.Assignment", SelectedAssignment.Number);
        Fact("Return.Field.Holder", SelectedAssignment.Holder);
        Fact("Workflow.Field.When", EffectiveText);
        foreach (var line in Chosen)
        {
            var condition = line.Condition is null ? L["Return.NoCondition"] : Reference.LookupName(line.Condition.Id);
            ReviewFacts.Add(new ReviewFact(line.Item, $"{L.Format("Receive.Review.Quantity", line.Chosen)} · {condition}"));
        }
    }

    protected override async Task SubmitCoreAsync(CancellationToken ct)
    {
        if (PendingDraft is null)
        {
            var lines = Chosen.Select(l => new ReturnLineInput(l.Issued.Id, l.Chosen!.Value, l.Condition?.Id, string.IsNullOrWhiteSpace(l.LineRemarks) ? null : l.LineRemarks.Trim())).ToList();
            PendingDraft = await Api.CreateReturnAsync(SelectedAssignment!.Assignment.Id, new ReturnRequest(EffectiveAtUtc()!.Value, lines), ct, KeyFor("return"));
        }

        await SubmitDraftAsync("Kind.RETURN", ct);
        ReplacementPersonId = SelectedAssignment!.Assignment.PersonId;
    }

    /// <summary>Holder of the returned items (for "issue replacement").</summary>
    [ObservableProperty]
    public partial Guid? ReplacementPersonId { get; set; }

    [RelayCommand]
    private Task IssueReplacementAsync() => NavigateAsync(PageKey.Issue, ReplacementPersonId);

    protected override void ResetForm()
    {
        SelectedAssignment = null;
        Lines.Clear();
        Remarks = SourceReference = null;
        _ = LoadSafelyAsync(CancellationToken.None);
    }
}

/// <summary>
/// Replace equipment: recorded as a return (with the condition of what comes back) followed by a
/// separate issue of the replacement — two records, never an automatic swap.
/// </summary>
public sealed class ReplaceViewModel(PageContext context) : ReturnViewModel(context)
{
    public override string TitleKey => "Nav.Replace";

    public override string? SubtitleKey => "Replace.Subtitle";

    public override bool IsReplacement => true;
}
