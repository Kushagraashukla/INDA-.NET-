using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Localization;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

/// <summary>A code with its localized label, for the pick lists of the duty screens.</summary>
public sealed record DutyOption(string Code, string Label)
{
    public static DutyOption Of(string prefix, string code) => new(code, Loc.Instance[prefix + code]);
}

public sealed record DutyIndentRow(DutyIndentListItem Item, string? NextStep = null)
{
    public string Status => Loc.Instance["DutyIndent." + Item.StatusCode];

    public string Activity => Loc.Instance["DutyActivity." + Item.ActivityTypeCode];

    public string Reason => Item.LastReason ?? string.Empty;

    public string Window => $"{Item.ExpectedIssueAt.ToLocalTime():dd MMM, HHmm}"
        + (Item.ExpectedReturnAt is { } r ? $" → {r.ToLocalTime():dd MMM, HHmm}" : $" → {Loc.Instance["Duty.NoReturnDate"]}");

    public string Progress => $"{Item.IssuedLines}/{Item.LineCount}";
}

/// <summary>
/// One indent line. <paramref name="InFlight"/> is the quantity already prepared by the Kote NCO but not yet issued (waiting for the Kote JCO's
/// counter-check, or for the second-person approval when <paramref name="AwaitingApproval"/>); it is not offered again for preparation.
/// </summary>
public sealed record DutyIndentLineRow(DutyIndentLineView Line, int InFlight = 0, bool AwaitingApproval = false)
{
    public string Status => InFlight > 0
        ? Loc.Instance.Format(AwaitingApproval ? "DutyDesk.Line.Verified" : "DutyDesk.Line.Prepared", InFlight)
        : Loc.Instance["DutyIndentLine." + Line.StatusCode];

    public int Remaining => Line.StatusCode == "OPEN" ? Math.Max(0, (Line.ApprovedQuantity ?? Line.RequestedQuantity) - Line.IssuedQuantity - InFlight) : 0;

    public bool HasInFlight => InFlight > 0;

    public string Quantities => $"{Line.IssuedQuantity}/{Line.ApprovedQuantity ?? Line.RequestedQuantity}" + (InFlight > 0 ? $" (+{InFlight})" : string.Empty);
}

/// <summary>One row of the Havildar's indent view: an indent line with the state of its latest issue line, in one plain sentence.</summary>
public sealed record DutyProgressRow(DutyIndentLineView Line, DutyIssueRow? Issue, string IndentStatusCode)
{
    public string Where => Issue?.Next ?? Loc.Instance["DutyIndentNext." + IndentStatusCode];

    public bool IsDone => Issue?.Line.StatusCode == "RETURNED" || Issue is { Line.StatusCode: "ISSUED" or "HANDED_OVER", Line.AcknowledgedAt: not null };
}

public sealed record DutyIssueRow(DutyIssueLineView Line)
{
    public string Status => Loc.Instance["DutyLine." + Line.StatusCode];

    public string Serial => Line.SerialNumber ?? (Line.LotNumber is { } lot ? $"{Loc.Instance["Duty.Lot"]} {lot}" : "—");

    public string Quantity => Line.SerialNumber is not null ? "1" : $"{Line.ReturnedQuantity}/{Line.Quantity}";

    /// <summary>The Havildar can record the soldier's receipt only while the item is out and the receipt is not yet recorded.</summary>
    public bool CanAcknowledge => Line.StatusCode is "ISSUED" or "HANDED_OVER" && Line.AcknowledgedAt is null;

    /// <summary>One plain sentence: where this item stands and who has to act next.</summary>
    public string Next => Line.StatusCode switch
    {
        "ISSUED" or "HANDED_OVER" => Line.AcknowledgedAt is { } at
            ? Loc.Instance.Format("DutyNext.Received", at.ToLocalTime().ToString("dd MMM, HHmm", Loc.Instance.Culture))
            : Loc.Instance["DutyNext.ISSUED"],
        var code => Loc.Instance["DutyNext." + code],
    };

    public string Acknowledged => Line.AcknowledgedAt is { } at ? $"{Line.AcknowledgedPersonName} · {at.ToLocalTime():dd MMM, HHmm}" : Loc.Instance["Duty.NotAcknowledged"];

    public string Condition => Line.ReturnConditionCode is { } c ? Loc.Instance["DutyCondition." + c] : string.Empty;

    public string Flags => string.Join(" · ", new[]
    {
        Line.IsOverdue ? Loc.Instance["Duty.Flag.Overdue"] : null,
        Line.MismatchCount > 0 ? Loc.Instance.Format("Duty.Flag.Mismatch", Line.MismatchSerialNumber ?? "?", Line.MismatchCount) : null,
        Line.NeedsApproval ? Loc.Instance["Duty.Flag.NeedsApproval"] : null,
        Line.HandoverToName is { } to ? Loc.Instance.Format("Duty.Flag.HandedOver", to) : null,
        Line.DefectNumber is { } d ? Loc.Instance.Format("Duty.Flag.Defect", d) : null,
        Line.DiscrepancyNumber is { } x ? Loc.Instance.Format("Duty.Flag.Discrepancy", x) : null,
    }.Where(x => x is not null));

    public string Disposition => Line.DispositionCode is { } d ? Loc.Instance["DutyDisposition." + d] : string.Empty;

    public string IssuedAtText => Line.IssuedAt?.ToLocalTime().ToString("dd MMM, HHmm", Loc.Instance.Culture) ?? string.Empty;

    public string ReturnedAtText => Line.ReturnedAt?.ToLocalTime().ToString("dd MMM, HHmm", Loc.Instance.Culture) ?? string.Empty;

    public string Soldier => $"{Line.PersonName} ({Line.PersonnelNumber})";
}

/// <summary>The duty process bar of one indent: its steps, and the status label when the indent is off the main chain.</summary>
public sealed record DutyFlowView(IReadOnlyList<StageStep> Steps, string? OffChain);

/// <summary>
/// Builds the W2 process bar from existing data only: the indent status plus the state of each indent line's live issue line.
/// Steps: raised → approved → counter-check (prepared/verified) → out on duty → return check → completed. While the indent is open, the
/// current step is the earliest one not yet reached by every non-cancelled line.
/// </summary>
public static class DutyFlow
{
    private static readonly string[] Keys = ["Raised", "Approved", "CounterCheck", "Out", "ReturnCheck", "Completed"];

    public static DutyFlowView Build(string indentStatus, IEnumerable<DutyIndentLineView> lines, IEnumerable<DutyIssueLineView> issueLines)
    {
        var t = Loc.Instance;
        int current;
        string? off = null;
        switch (indentStatus)
        {
            case "RAISED":
                current = 0;
                break;
            case "COMPLETED":
                current = Keys.Length;
                break;
            case "APPROVED":
                current = Keys.Length - 1;
                var issues = issueLines.ToList();
                foreach (var line in lines.Where(l => l.StatusCode != "CANCELLED"))
                {
                    var live = issues.Where(i => i.IndentLineId == line.Id && i.StatusCode is not ("REJECTED" or "CANCELLED")).ToList();
                    var stage = live.Count == 0 ? 1 : live.Min(i => i.StatusCode switch
                    {
                        "PREPARED" or "VERIFIED" => 2,
                        "ISSUED" or "HANDED_OVER" => 3,
                        "RETURN_PREPARED" => 4,
                        _ => 5,
                    });
                    current = Math.Min(current, stage);
                }

                break;
            default:
                current = -1;
                off = t["DutyIndent." + indentStatus];
                break;
        }

        var steps = Keys.Select((k, i) => new StageStep(t["DutyFlow." + k], i < current ? "Done" : i == current ? "Current" : "Upcoming")).ToList();
        return new DutyFlowView(steps, off);
    }
}

/// <summary>Shared helpers of the four duty screens (printing, time entry).</summary>
public static class DutyText
{
    public static async Task<string> DownloadAsync(InventoryApi api, string kind, Guid? unitId, Guid? id, DateOnly? date, string reference, CancellationToken ct)
    {
        var file = await api.DutyDocumentAsync(kind, unitId, id, date, ct);
        var folder = Path.Combine(Path.GetTempPath(), "InventoryPrint");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"duty-{kind}-{reference}.html");
        await File.WriteAllBytesAsync(path, file.Content, ct);
        return path;
    }

    /// <summary>Combines a date and an "HH:mm" entry (local time) into a UTC instant; false when either is missing or malformed.</summary>
    public static bool TryCombine(DateTime? date, string? time, out DateTime utc)
    {
        utc = default;
        if (date is null || string.IsNullOrWhiteSpace(time)
            || !TimeSpan.TryParseExact(time.Trim().Replace(":", string.Empty, StringComparison.Ordinal).PadLeft(4, '0'), "hhmm", CultureInfo.InvariantCulture, out var span))
        {
            return false;
        }

        utc = DateTime.SpecifyKind(date.Value.Date + span, DateTimeKind.Local).ToUniversalTime();
        return true;
    }

    public static string Describe(DutyIssueLineView l)
    {
        var t = Loc.Instance;
        var lines = new List<string>
        {
            $"{l.IndentNumber} — {t["DutyLine." + l.StatusCode]}",
            $"{l.PersonName} ({l.PersonnelNumber}) · {l.ItemName}",
            $"{t["Duty.Col.Serial"]}: {l.SerialNumber ?? l.LotNumber ?? "—"}",
            $"{t["Duty.Col.PreparedBy"]}: {l.PreparedByName ?? "—"} · {t["Duty.Col.VerifiedBy"]}: {l.VerifiedByName ?? "—"}",
        };
        if (l.ReturnedAt is not null || l.MismatchCount > 0)
        {
            lines.Add($"{t["Duty.Col.Returned"]}: {l.ReturnedByName ?? "—"} · {t["Duty.Col.Condition"]}: {(l.ReturnConditionCode is { } c ? t["DutyCondition." + c] : "—")}");
        }

        if (l.MismatchCount > 0)
        {
            lines.Add(t.Format("Duty.Flag.Mismatch", l.MismatchSerialNumber ?? "?", l.MismatchCount));
        }

        if (!string.IsNullOrWhiteSpace(l.ConditionRemarks))
        {
            lines.Add($"{t["Duty.Field.ConditionRemarks"]}: {l.ConditionRemarks}");
        }

        return string.Join(Environment.NewLine, lines);
    }
}

/// <summary>
/// W2 steps 1-2 and 5, Company Havildar: raise the duty indent (named soldiers and items), submit it, follow its approval, read the reason
/// when it comes back, send it again or cancel it, and record the soldier's acknowledgement. The HAV approves nothing.
/// </summary>
public sealed partial class DutyIndentPortalViewModel(PageContext context) : PageViewModel(context)
{
    private string _attempt = Guid.NewGuid().ToString("N");

    /// <summary>Soldiers are registered on the Personnel page; the shortcut is offered only to those allowed to register.</summary>
    public bool CanAddSoldier => Session.Can(Capability.PersonnelManage) && Session.Can(Capability.PersonnelView);

    [RelayCommand]
    private Task AddSoldierAsync() => NavigateAsync(PageKey.Personnel, "register");

    public override string TitleKey => "Nav.DutyIndents";

    public override string GroupKey => "Nav.Group.Demands";

    public override string? SubtitleKey => "DutyIndent.Subtitle";

    public IReadOnlyList<DutyOption> Activities { get; } = new[] { "DUTY", "PARADE", "TRAINING" }.Select(c => DutyOption.Of("DutyActivity.", c)).ToList();

    public IReadOnlyList<ItemTypeListItem> ItemTypes => Reference.ItemTypes.Where(i => i.IsActive).OrderBy(i => i.Nomenclature, StringComparer.CurrentCultureIgnoreCase).ToList();


    public ObservableCollection<DraftLine> Draft { get; } = [];

    public ObservableCollection<DutyIndentRow> Items { get; } = [];

    public ObservableCollection<IssueStageRow> History { get; } = [];

    public ObservableCollection<DutyIndentLineRow> Lines { get; } = [];

    public ObservableCollection<DutyIssueRow> IssueLines { get; } = [];

    [ObservableProperty]
    public partial DutyOption? SelectedActivity { get; set; }

    [ObservableProperty]
    public partial string? DutyReference { get; set; }

    [ObservableProperty]
    public partial DateTime? IssueDate { get; set; } = DateTime.Today;

    [ObservableProperty]
    public partial string? IssueTime { get; set; } = "06:00";

    [ObservableProperty]
    public partial DateTime? ReturnDate { get; set; } = DateTime.Today;

    [ObservableProperty]
    public partial string? ReturnTime { get; set; } = "18:00";

    [ObservableProperty]
    public partial string? Remarks { get; set; }

    [ObservableProperty]
    public partial string? Search { get; set; }

    [ObservableProperty]
    public partial ItemTypeListItem? SelectedItemType { get; set; }

    [ObservableProperty]
    public partial string? QuantityText { get; set; } = "1";

    [ObservableProperty]
    public partial DraftLine? SelectedDraft { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(CanSendAgain), nameof(CanCancel))]
    public partial DutyIndentRow? Selected { get; set; }

    /// <summary>Everything about the selected indent in one table: each line with where it stands and who acts next.</summary>
    public ObservableCollection<DutyProgressRow> Progress { get; } = [];

    [ObservableProperty]
    public partial DutyProgressRow? SelectedProgress { get; set; }

    /// <summary>The selected indent's process bar.</summary>
    [ObservableProperty]
    public partial DutyFlowView? Flow { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAcknowledgeSelected), nameof(HasSelectedLineNote), nameof(ShowRemarks))]
    public partial DutyIssueRow? SelectedIssueLine { get; set; }

    /// <summary>The receipt button exists only while the selected item is out on duty and its receipt is not recorded yet.</summary>
    public bool CanAcknowledgeSelected => CanRaise && SelectedIssueLine is { CanAcknowledge: true };

    public bool HasSelectedLineNote => SelectedProgress is not null && !CanAcknowledgeSelected;

    public string? SelectedLineNote => SelectedProgress?.Where;

    public string? AcknowledgeQuestion => SelectedIssueLine is { } l
        ? L.Format("DutyIndent.ReceiptQuestion", l.Line.PersonName, l.Line.ItemName) : null;

    /// <summary>False: "My indents" (follow and record receipts). True: "New indent" (the raise form). The two never share a screen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowList))]
    public partial bool ShowRaise { get; set; }

    public bool ShowList => !ShowRaise;

    public bool ShowRemarks => CanAcknowledgeSelected || CanCancel;

    [RelayCommand]
    private void OpenNewIndent() => ShowRaise = true;

    [RelayCommand]
    private void OpenMyIndents() => ShowRaise = false;

    partial void OnSelectedProgressChanged(DutyProgressRow? value)
    {
        SelectedIssueLine = value?.Issue;
        OnPropertyChanged(nameof(SelectedLineNote));
        OnPropertyChanged(nameof(HasSelectedLineNote));
        OnPropertyChanged(nameof(AcknowledgeQuestion));
        OnPropertyChanged(nameof(ShowRemarks));
    }

    [ObservableProperty]
    public partial string? Problem { get; set; }

    [ObservableProperty]
    public partial string? DetailSummary { get; set; }

    public bool IsTraining => SelectedActivity?.Code == "TRAINING";

    public bool CanRaise => Session.Can(Capability.DutyRaise);

    public bool HasSelection => Selected is not null;

    public bool CanSendAgain => CanRaise && Selected?.Item.StatusCode is "RETURNED" or "DRAFT";

    public bool CanCancel => CanRaise && Selected?.Item.StatusCode is "DRAFT" or "RETURNED" or "APPROVED" or "RAISED";

    public bool HasDraft => Draft.Count > 0;

    partial void OnSelectedActivityChanged(DutyOption? value) => OnPropertyChanged(nameof(IsTraining));

    partial void OnSelectedChanged(DutyIndentRow? value)
    {
        OnPropertyChanged(nameof(ShowRemarks));
        _ = LoadDetailAsync(value, CancellationToken.None);
    }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        SelectedActivity ??= Activities[0];
        await ReloadIndentsAsync(ct);
        await SearchSoldiersAsync(ct);
        return true;
    }

    private async Task ReloadIndentsAsync(CancellationToken ct)
    {
        var selectedId = Selected?.Item.Id;
        var items = (await Api.DutyIndentsAsync(UnitId, ct)).Where(i => !i.IsDirect).ToList();
        Items.Clear();
        foreach (var item in items)
        {
            Items.Add(new DutyIndentRow(item));
        }

        Selected = selectedId is { } id ? Items.FirstOrDefault(i => i.Item.Id == id) : null;
    }

    /// <summary>Soldiers with a tick box: one or many can be ticked, and a tick survives a new search.</summary>
    public ObservableCollection<SoldierChoice> Choices { get; } = [];

    private readonly Dictionary<Guid, SoldierListItem> _ticked = [];

    [ObservableProperty]
    public partial string TickedText { get; set; } = string.Empty;

    private void OnTicked(SoldierChoice choice)
    {
        if (choice.IsChecked)
        {
            // One soldier at a time: ticking a soldier unticks the one ticked before.
            foreach (var other in Choices.Where(c => c.IsChecked && c != choice).ToList())
            {
                other.IsChecked = false;
            }

            _ticked.Clear();
            _ticked[choice.Soldier.PersonId] = choice.Soldier;
        }
        else
        {
            _ticked.Remove(choice.Soldier.PersonId);
        }

        TickedText = _ticked.Count == 0 ? L["DutyIndent.Ticked.None"] : L.Format("DutyIndent.Ticked.Count", _ticked.Count);
        Preview.Select(_ticked.Values.FirstOrDefault());
    }

    /// <summary>The ticked soldier as a stable record preview with an on-demand quick view.</summary>
    public SoldierPreview Preview => field ??= new((id, ct) => Api.SoldierSummaryAsync(id, ct), ClearTicks);

    private void OpenDetails(SoldierListItem soldier) => _ = Preview.ShowAsync(soldier);

    [RelayCommand]
    private async Task SearchSoldiersAsync(CancellationToken ct)
    {
        var soldiers = await Api.DutySoldiersAsync(UnitId, Search, ct);
        Choices.Clear();
        // Soldiers already ticked stay in the list (and ticked) even if the new search no longer finds them.
        foreach (var kept in _ticked.Values.Where(k => soldiers.All(s => s.PersonId != k.PersonId)))
        {
            Choices.Add(new SoldierChoice(kept, OnTicked, OpenDetails) { IsChecked = true });
        }

        foreach (var s in soldiers)
        {
            Choices.Add(new SoldierChoice(s, OnTicked, OpenDetails) { IsChecked = _ticked.ContainsKey(s.PersonId) });
        }

        TickedText = _ticked.Count == 0 ? L["DutyIndent.Ticked.None"] : L.Format("DutyIndent.Ticked.Count", _ticked.Count);
    }

    [RelayCommand]
    private void ClearTicks()
    {
        foreach (var c in Choices.Where(c => c.IsChecked).ToList())
        {
            c.IsChecked = false;
        }
    }

    private async Task LoadDetailAsync(DutyIndentRow? row, CancellationToken ct)
    {
        History.Clear();
        Lines.Clear();
        IssueLines.Clear();
        Progress.Clear();
        SelectedProgress = null;
        DetailSummary = null;
        Flow = null;
        if (row is null)
        {
            return;
        }

        try
        {
            var detail = await Api.DutyIndentAsync(row.Item.Id, ct);
            foreach (var stage in detail.Stages)
            {
                History.Add(new IssueStageRow(stage));
            }

            foreach (var line in detail.Lines)
            {
                Lines.Add(new DutyIndentLineRow(line));
            }

            foreach (var line in detail.IssueLines)
            {
                IssueLines.Add(new DutyIssueRow(line));
            }

            foreach (var line in detail.Lines.OrderBy(x => x.LineNo))
            {
                // The live issue line of this indent line (a rejected or cancelled one only counts when nothing else exists).
                var mine = IssueLines.Where(i => i.Line.IndentLineId == line.Id).OrderByDescending(i => i.Line.PreparedAt).ToList();
                var current = mine.FirstOrDefault(i => i.Line.StatusCode is not ("REJECTED" or "CANCELLED")) ?? mine.FirstOrDefault();
                Progress.Add(new DutyProgressRow(line, current, detail.Item.StatusCode));
            }

            SelectedProgress = Progress.FirstOrDefault(p => p.Issue is { CanAcknowledge: true }) ?? Progress.FirstOrDefault();
            Flow = DutyFlow.Build(detail.Item.StatusCode, detail.Lines, detail.IssueLines);

            var l = L;
            DetailSummary = string.Join(Environment.NewLine, new[]
            {
                $"{detail.Item.IndentNumber} — {row.Status} · {row.Activity} · {detail.Item.DutyReference}",
                $"{l["Duty.Window"]}: {row.Window}",
                detail.Item.LastReason is { Length: > 0 } reason ? $"{l["Hav.Col.Reason"]}: {reason}" : null,
            }.Where(x => x is not null));
        }
        catch (ApiException ex)
        {
            Problem = ex.Message;
        }
    }

    /// <summary>Adds the chosen item and quantity for the ticked soldier (the tick stays, so a second item can follow).</summary>
    [RelayCommand]
    private void AddLine()
    {
        Problem = null;
        if (_ticked.Count == 0)
        {
            Problem = L["DutyIndent.Problem.Tick"];
            return;
        }

        if (SelectedItemType is null || !int.TryParse(QuantityText, NumberStyles.None, CultureInfo.InvariantCulture, out var quantity) || quantity < 1)
        {
            Problem = L["DutyIndent.Problem.Line"];
            return;
        }

        foreach (var soldier in _ticked.Values.ToList())
        {
            Draft.Add(new DraftLine(SelectedItemType, soldier, quantity));
        }

        OnPropertyChanged(nameof(HasDraft));
    }

    [RelayCommand]
    private void RemoveLine()
    {
        if (SelectedDraft is { } line)
        {
            Draft.Remove(line);
            OnPropertyChanged(nameof(HasDraft));
        }
    }

    /// <summary>Step 1: saves the indent and sends it to the Company Commander; the IND number comes from the API.</summary>
    [RelayCommand]
    private async Task RaiseAsync(CancellationToken ct)
    {
        Problem = null;
        if (SelectedActivity is null || string.IsNullOrWhiteSpace(DutyReference) || Draft.Count == 0 || !DutyText.TryCombine(IssueDate, IssueTime, out var issue))
        {
            Problem = L["DutyIndent.Problem.Missing"];
            return;
        }

        DateTime? back = null;
        if (!IsTraining || !string.IsNullOrWhiteSpace(ReturnTime) && ReturnDate is not null)
        {
            if (!DutyText.TryCombine(ReturnDate, ReturnTime, out var parsed) || parsed <= issue)
            {
                Problem = L["DutyIndent.Problem.Return"];
                return;
            }

            back = parsed;
        }

        DutyIndentSaved? saved = null;
        var command = new SaveDutyIndent(
            UnitId, SelectedActivity.Code, DutyReference.Trim(), issue, back, string.IsNullOrWhiteSpace(Remarks) ? null : Remarks.Trim(),
            [.. Draft.Select(d => new DutyIndentLineInput(d.Item.Id, d.Soldier.PersonId, d.Quantity))]);
        if (await RunActionAsync(async () =>
            {
                saved = await Api.CreateDutyIndentAsync(command, ct, _attempt);
                await Api.SubmitDutyIndentAsync(saved.IndentId, ct, _attempt + "-submit");
            }))
        {
            var detail = saved!.Warnings.Count == 0 ? L["DutyIndent.Raised.Detail"] : string.Join(" ", saved.Warnings);
            AnnounceInline(UserMessage.Success(L.Format("DutyIndent.Raised", saved.IndentNumber), detail), L.Format("DutyIndent.Raised", saved.IndentNumber), saved.IndentNumber);
            _attempt = Guid.NewGuid().ToString("N");
            Draft.Clear();
            DutyReference = Remarks = null;
            OnPropertyChanged(nameof(HasDraft));
            ShowRaise = false;
            await LoadSafelyAsync(ct);
            Selected = Items.FirstOrDefault(i => i.Item.Id == saved.IndentId);
        }
    }

    [RelayCommand]
    private async Task SendAgainAsync(CancellationToken ct)
    {
        if (Selected is { } row && await RunActionAsync(() => Api.SubmitDutyIndentAsync(row.Item.Id, ct, Guid.NewGuid().ToString("N"))))
        {
            AnnounceInline(UserMessage.Success(L.Format("DutyIndent.Resent", row.Item.IndentNumber), L["DutyIndent.Raised.Detail"]), L.Format("DutyIndent.Resent", row.Item.IndentNumber), row.Item.IndentNumber);
            await LoadSafelyAsync(ct);
        }
    }

    /// <summary>Cancels the selected indent before anything is issued; the reason is typed in the remarks box.</summary>
    [RelayCommand]
    private async Task CancelAsync(CancellationToken ct)
    {
        Problem = null;
        if (Selected is not { } row)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(Remarks))
        {
            Problem = L["Duty.Problem.Reason"];
            return;
        }

        if (await RunActionAsync(() => Api.CancelDutyIndentAsync(row.Item.Id, Remarks.Trim(), ct)))
        {
            AnnounceInline(UserMessage.Success(L.Format("DutyIndent.Cancelled", row.Item.IndentNumber), L["DutyIndent.Cancelled.Detail"]), L.Format("DutyIndent.Cancelled", row.Item.IndentNumber), row.Item.IndentNumber);
            Remarks = null;
            await LoadSafelyAsync(ct);
        }
    }

    /// <summary>Step 5: the HAV records the soldier's receipt of the selected issued line.</summary>
    [RelayCommand]
    private async Task AcknowledgeAsync(CancellationToken ct)
    {
        if (SelectedIssueLine is not { } line)
        {
            Problem = L["Duty.Problem.SelectLine"];
            return;
        }

        if (await RunActionAsync(() => Api.AcknowledgeDutyAsync(line.Line.Id, string.IsNullOrWhiteSpace(Remarks) ? null : Remarks.Trim(), ct)))
        {
            AnnounceInline(UserMessage.Success(L.Format("Duty.Acknowledged", line.Line.PersonName), L["Duty.Acknowledged.Detail"]), L.Format("Duty.Acknowledged", line.Line.PersonName), line.Line.IndentNumber);
            Remarks = null;
            await LoadDetailAsync(Selected, ct);
        }
    }

    [RelayCommand]
    private async Task PrintAsync()
    {
        if (Selected is not { } row)
        {
            return;
        }

        string? path = null;
        if (await RunActionAsync(async () => path = await DutyText.DownloadAsync(Api, "indent-form", null, row.Item.Id, null, row.Item.IndentNumber, CancellationToken.None)))
        {
            Dialogs.OpenFile(path!);
        }
    }
}

/// <summary>A soldier in the pick list, with a tick box.</summary>
public sealed partial class SoldierChoice(SoldierListItem soldier, Action<SoldierChoice> ticked, Action<SoldierListItem>? details = null) : ObservableObject
{
    [RelayCommand]
    private void ShowDetails() => details?.Invoke(Soldier);

    public SoldierListItem Soldier { get; } = soldier;

    public string Label => $"{Soldier.FullName}  ·  {Soldier.PersonnelNumber}  ·  {Soldier.RankName}";

    [ObservableProperty]
    public partial bool IsChecked { get; set; }

    partial void OnIsCheckedChanged(bool value) => ticked(this);
}

/// <summary>One line of the indent being drafted: an item type, the named soldier and the quantity.</summary>
public sealed record DraftLine(ItemTypeListItem Item, SoldierListItem Soldier, int Quantity)
{
    public string ItemName => Item.Nomenclature;

    public string SoldierName => $"{Soldier.FullName} ({Soldier.PersonnelNumber})";
}

/// <summary>
/// W2 steps 3 and 6, Kote NCO: prepares the issue of actual serials (or a lot quantity) against an approved indent, presents the returns
/// (a wrong serial is refused and reported), records an interim handover, reports a damaged return to maintenance and cancels a no-show line.
/// Stock moves only after the Kote JCO's verification, in the API.
/// </summary>
public sealed partial class DutyDeskViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.DutyDesk";

    public override string GroupKey => "Nav.Group.Demands";

    public override string? SubtitleKey => "DutyDesk.Subtitle";

    public IReadOnlyList<DutyOption> Conditions { get; } = new[] { "SERVICEABLE", "DEFECT_REPORTED" }.Select(c => DutyOption.Of("DutyCondition.", c)).ToList();

    public ObservableCollection<DutyIndentRow> Approved { get; } = [];

    public ObservableCollection<DutyIndentLineRow> Lines { get; } = [];

    public ObservableCollection<DutyAvailableSerial> Serials { get; } = [];

    public ObservableCollection<DutyAvailableLot> Lots { get; } = [];

    public ObservableCollection<DutyIssueRow> Waiting { get; } = [];

    public ObservableCollection<DutyIssueRow> Out { get; } = [];

    public ObservableCollection<DutyIssueRow> Damaged { get; } = [];

    public ObservableCollection<SoldierListItem> Soldiers { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasIndent))]
    public partial DutyIndentRow? SelectedIndent { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLot), nameof(CanPrepare), nameof(ShowLotFields), nameof(ShowSerialField), nameof(HasInFlightLine))]
    public partial DutyIndentLineRow? SelectedLine { get; set; }

    [ObservableProperty]
    public partial DutyAvailableSerial? SelectedSerial { get; set; }

    [ObservableProperty]
    public partial DutyAvailableLot? SelectedLot { get; set; }

    [ObservableProperty]
    public partial string? LotQuantity { get; set; }

    [ObservableProperty]
    public partial StoreListItem? SelectedStore { get; set; }

    /// <summary>
    /// Stores for items issued by quantity without a lot. A company indent is usually served from the battalion store, so the stores of the whole
    /// battalion are offered when the Kote NCO may see them; otherwise only the working unit's own stores.
    /// </summary>
    [ObservableProperty]
    public partial IReadOnlyList<StoreListItem> Stores { get; set; } = [];

    private async Task LoadStoresAsync(CancellationToken ct)
    {
        var top = Session.CurrentUnit;
        while (top?.ParentUnitId is { } parent && Session.Units.FirstOrDefault(u => u.Id == parent) is { } up)
        {
            top = up;
        }

        try
        {
            var all = new List<StoreListItem>();
            if (top is not null)
            {
                var page = await Api.StoresAsync(new ListQuery(Take: 200, UnitId: top.Id, Sort: "storeCode"), ct);
                all.AddRange(page.Items.Where(s => s.IsActive));
            }

            Stores = all.Count > 0 ? all : Reference.Stores;
        }
        catch (ApiException)
        {
            Stores = Reference.Stores;
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOutSelection), nameof(OutIsSerialized), nameof(OutIsQuantity))]
    public partial DutyIssueRow? SelectedOut { get; set; }

    [ObservableProperty]
    public partial string? ReturnSerial { get; set; }

    [ObservableProperty]
    public partial string? ReturnQuantity { get; set; }

    [ObservableProperty]
    public partial DutyOption? SelectedCondition { get; set; }

    [ObservableProperty]
    public partial string? ConditionRemarks { get; set; }

    [ObservableProperty]
    public partial string? Search { get; set; }

    [ObservableProperty]
    public partial SoldierListItem? SelectedSoldier { get; set; }

    [ObservableProperty]
    public partial string? Reason { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDamagedSelection), nameof(CanReportSelectedDefect))]
    public partial DutyIssueRow? SelectedDamaged { get; set; }

    [ObservableProperty]
    public partial string? DefectText { get; set; }

    [ObservableProperty]
    public partial string? Problem { get; set; }

    [ObservableProperty]
    public partial string? ReturnProblem { get; set; }

    [ObservableProperty]
    public partial string? OutDetail { get; set; }

    // ---- Three clear tabs instead of one long page: 1 give out, 2 take back, 3 damaged ----

    /// <summary>0 = give out to soldiers, 1 = out on duty / take back, 2 = damaged returns.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowIssue), nameof(ShowOut), nameof(ShowDamaged))]
    public partial int Section { get; set; }

    public bool ShowIssue => Section == 0;

    public bool ShowOut => Section == 1;

    public bool ShowDamaged => Section == 2;

    [ObservableProperty]
    public partial string IssueTabText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string OutTabText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DamagedTabText { get; set; } = string.Empty;

    [RelayCommand]
    private void OpenSection(string? index) => Section = int.TryParse(index, out var i) ? i : 0;

    public bool HasOutSelection => SelectedOut is not null;

    /// <summary>A serialized item comes back by its serial number: the serial is required.</summary>
    public bool OutIsSerialized => SelectedOut is { Line.SerialNumber: not null };

    /// <summary>An item issued by quantity comes back by quantity.</summary>
    public bool OutIsQuantity => SelectedOut is { Line.SerialNumber: null };

    public bool HasDamagedSelection => SelectedDamaged is not null;

    public bool CanReportSelectedDefect => CanReportDefect && SelectedDamaged is not null;

    private void UpdateTabs()
    {
        IssueTabText = L.Format("DutyDesk.Tab.Issue", Approved.Count);
        OutTabText = L.Format("DutyDesk.Tab.Out", Out.Count);
        DamagedTabText = L.Format("DutyDesk.Tab.Damaged", Damaged.Count);
        HasWaiting = Waiting.Count > 0;
    }

    public bool HasIndent => SelectedIndent is not null;

    public bool IsLot => SelectedLine is { Line.IsSerialized: false };

    public bool CanPrepare => SelectedLine is { Remaining: > 0 };

    public bool ShowLotFields => IsLot && CanPrepare;

    /// <summary>A serialized item is given out by serial number: the serial must be chosen.</summary>
    public bool ShowSerialField => CanPrepare && !IsLot;

    [ObservableProperty]
    public partial bool HasWaiting { get; set; }

    /// <summary>Why a soldier's line is cancelled (separate from the handover reason).</summary>
    [ObservableProperty]
    public partial string? CancelReason { get; set; }

    /// <summary>The selected line has been prepared and now waits for someone else: the form is hidden and a status line explains what happens next.</summary>
    public bool HasInFlightLine => SelectedLine is { HasInFlight: true };

    public bool CanReportDefect => Session.Can(Capability.MaintenanceRecord);

    public bool CanIssue => Session.Can(Capability.DutyIssue);

    partial void OnSelectedIndentChanged(DutyIndentRow? value) => _ = LoadIndentAsync(value, CancellationToken.None);

    partial void OnSelectedLineChanged(DutyIndentLineRow? value) => _ = LoadAvailableAsync(value, CancellationToken.None);

    partial void OnSelectedOutChanged(DutyIssueRow? value)
    {
        OutDetail = value is null ? null : DutyText.Describe(value.Line);
        ReturnProblem = null;
        ReturnSerial = ReturnQuantity = ConditionRemarks = null;
        if (value is { Line.SerialNumber: null } quantityLine)
        {
            ReturnQuantity = Math.Max(1, quantityLine.Line.Quantity - quantityLine.Line.ReturnedQuantity).ToString(CultureInfo.InvariantCulture);
        }
    }

    private Guid? _focusId;

    /// <summary>Opened from "Your pending work" with the record id: that record is selected so the person lands on the work, not on a list.</summary>
    public override Task OnNavigatedToAsync(object? parameter, CancellationToken ct)
    {
        _focusId = parameter as Guid?;
        return base.OnNavigatedToAsync(parameter, ct);
    }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        SelectedCondition ??= Conditions[0];
        await LoadStoresAsync(ct);
        var selected = _focusId ?? SelectedIndent?.Item.Id;
        _focusId = null;
        var indents = (await Api.DutyIndentsAsync(UnitId, ct)).Where(i => !i.IsDirect).ToList();
        Approved.Clear();
        var lines = (await Api.DutyIssueLinesAsync(UnitId, "PREPARED,VERIFIED,ISSUED,HANDED_OVER,RETURN_PREPARED,RETURNED", ct)).ToList();
        foreach (var i in indents.Where(i => i.StatusCode == "APPROVED"))
        {
            var mine = lines.Where(l => l.IndentId == i.Id).Select(l => l.StatusCode).ToList();
            var next = mine.Contains("PREPARED") ? L["DutyDesk.Next.Prepared"] : mine.Contains("VERIFIED") ? L["DutyDesk.Next.Verified"] : null;
            Approved.Add(new DutyIndentRow(i, next));
        }

        Waiting.Clear();
        Out.Clear();
        Damaged.Clear();
        foreach (var l in lines.Select(l => new DutyIssueRow(l)))
        {
            // A Company NCO's direct issue is not worked at this desk, except that a damaged return still has to be reported to maintenance here.
            if (l.Line.IsDirect && l.Line is not { ReturnConditionCode: "DEFECT_REPORTED", DefectId: null })
            {
                continue;
            }

            if (l.Line.StatusCode is "PREPARED" or "VERIFIED" or "RETURN_PREPARED")
            {
                Waiting.Add(l);
            }
            else if (l.Line.StatusCode is "ISSUED" or "HANDED_OVER")
            {
                Out.Add(l);
            }
            else if (l.Line is { ReturnConditionCode: "DEFECT_REPORTED", DefectId: null })
            {
                Damaged.Add(l);
            }
        }

        UpdateTabs();
        await SearchSoldiersAsync(ct);
        SelectedIndent = selected is { } id ? Approved.FirstOrDefault(i => i.Item.Id == id) : null;
        return true;
    }

    [RelayCommand]
    private async Task SearchSoldiersAsync(CancellationToken ct)
    {
        var soldiers = await Api.DutySoldiersAsync(UnitId, Search, ct);
        // A new search must not silently drop the soldier already chosen: keep the choice, show it in the list.
        var chosen = SelectedSoldier;
        Soldiers.Clear();
        foreach (var s in soldiers)
        {
            Soldiers.Add(s);
        }

        if (chosen is not null)
        {
            var same = Soldiers.FirstOrDefault(s => s.PersonId == chosen.PersonId);
            if (same is null)
            {
                Soldiers.Insert(0, chosen);
                same = chosen;
            }

            SelectedSoldier = same;
        }
    }

    /// <summary>The selected indent's process bar.</summary>
    [ObservableProperty]
    public partial DutyFlowView? Flow { get; set; }

    private async Task LoadIndentAsync(DutyIndentRow? row, CancellationToken ct)
    {
        Lines.Clear();
        Serials.Clear();
        Lots.Clear();
        SelectedLine = null;
        Flow = null;
        if (row is null)
        {
            return;
        }

        try
        {
            var detail = await Api.DutyIndentAsync(row.Item.Id, ct);
            Flow = DutyFlow.Build(detail.Item.StatusCode, detail.Lines, detail.IssueLines);
            foreach (var line in detail.Lines)
            {
                var flying = detail.IssueLines.Where(l => l.IndentLineId == line.Id && l.StatusCode is "PREPARED" or "VERIFIED").ToList();
                Lines.Add(new DutyIndentLineRow(line, flying.Sum(l => l.Quantity), flying.Count > 0 && flying.All(l => l.StatusCode == "VERIFIED")));
            }

            SelectedLine = Lines.FirstOrDefault();
        }
        catch (ApiException ex)
        {
            Problem = ex.Message;
        }
    }

    private async Task LoadAvailableAsync(DutyIndentLineRow? line, CancellationToken ct)
    {
        Serials.Clear();
        Lots.Clear();
        SelectedSerial = null;
        SelectedLot = null;
        if (line is null || SelectedIndent is not { } indent)
        {
            return;
        }

        try
        {
            var available = await Api.DutyAvailableAsync(indent.Item.Id, line.Line.ItemTypeId, ct);
            foreach (var s in available.Serials)
            {
                Serials.Add(s);
            }

            foreach (var l in available.Lots)
            {
                Lots.Add(l);
            }
        }
        catch (ApiException ex)
        {
            Problem = ex.Message;
        }
    }

    /// <summary>Step 3: records the chosen serial (or lot quantity) against the named soldier's line; the Kote JCO counter-checks it next.</summary>
    [RelayCommand]
    private async Task PrepareAsync(CancellationToken ct)
    {
        Problem = null;
        if (SelectedIndent is not { } indent || SelectedLine is not { } line)
        {
            Problem = L["DutyDesk.Problem.SelectLine"];
            return;
        }

        PrepareDutyIssueLine? item = null;
        Guid? store = null;
        if (line.Line.IsSerialized)
        {
            if (SelectedSerial is { } serial)
            {
                item = new PrepareDutyIssueLine(line.Line.Id, serial.SerializedItemId, null, 1);
                store = serial.StoreId;
            }
        }
        else if (int.TryParse(LotQuantity, NumberStyles.None, CultureInfo.InvariantCulture, out var quantity) && quantity > 0)
        {
            if (SelectedLot is { } lot)
            {
                item = new PrepareDutyIssueLine(line.Line.Id, null, lot.LotId, quantity);
                store = lot.StoreId;
            }
            else if (SelectedStore is { } chosen)
            {
                item = new PrepareDutyIssueLine(line.Line.Id, null, null, quantity);
                store = chosen.Id;
            }
        }

        if (item is null || store is null)
        {
            Problem = L["DutyDesk.Problem.Serial"];
            return;
        }

        if (await RunActionAsync(() => Api.PrepareDutyIssueAsync(new PrepareDutyIssue(indent.Item.Id, store.Value, [item]), ct, Guid.NewGuid().ToString("N"))))
        {
            AnnounceInline(UserMessage.Success(L.Format("DutyDesk.Prepared", line.Line.PersonName), L["DutyDesk.Prepared.Detail"]), L.Format("DutyDesk.Prepared", line.Line.PersonName), indent.Item.IndentNumber);
            LotQuantity = null;
            await LoadSafelyAsync(ct);
        }
    }

    /// <summary>A soldier who did not report: cancels the selected line (no stock has moved); the reason is typed in the reason box.</summary>
    [RelayCommand]
    private async Task CancelLineAsync(CancellationToken ct)
    {
        Problem = null;
        if (SelectedLine is not { } line)
        {
            Problem = L["DutyDesk.Problem.SelectLine"];
            return;
        }

        if (string.IsNullOrWhiteSpace(CancelReason))
        {
            Problem = L["Duty.Problem.Reason"];
            return;
        }

        if (await RunActionAsync(() => Api.CancelDutyIndentLineAsync(line.Line.Id, CancelReason.Trim(), ct)))
        {
            AnnounceInline(UserMessage.Success(L.Format("DutyDesk.LineCancelled", line.Line.PersonName), L["DutyDesk.LineCancelled.Detail"]), L.Format("DutyDesk.LineCancelled", line.Line.PersonName), null);
            CancelReason = null;
            await LoadSafelyAsync(ct);
        }
    }

    /// <summary>Step 6: presents the returned item. A serial that is not the issued one is refused, recorded and reported to the Kote JCO.</summary>
    [RelayCommand]
    private async Task ReturnAsync(CancellationToken ct)
    {
        ReturnProblem = null;
        Problem = null;
        if (SelectedOut is not { } row || SelectedCondition is null)
        {
            ReturnProblem = L["DutyDesk.Problem.SelectOut"];
            return;
        }

        int? quantity = null;
        if (row.Line.SerialNumber is null)
        {
            if (!int.TryParse(ReturnQuantity, NumberStyles.None, CultureInfo.InvariantCulture, out var q) || q < 1)
            {
                ReturnProblem = L["DutyDesk.Problem.ReturnQuantity"];
                return;
            }

            quantity = q;
        }
        else if (string.IsNullOrWhiteSpace(ReturnSerial))
        {
            ReturnProblem = L["DutyDesk.Problem.ReturnSerial"];
            return;
        }

        DutyReturnOutcome? outcome = null;
        var command = new PrepareDutyReturn(row.Line.Id, string.IsNullOrWhiteSpace(ReturnSerial) ? null : ReturnSerial.Trim(), quantity, SelectedCondition.Code, string.IsNullOrWhiteSpace(ConditionRemarks) ? null : ConditionRemarks.Trim());
        if (!await RunActionAsync(async () => outcome = await Api.PrepareDutyReturnAsync(command, ct)))
        {
            return;
        }

        if (outcome is { Accepted: false })
        {
            ReturnProblem = outcome.Message ?? L["DutyDesk.Return.Refused"];
            AnnounceInline(new UserMessage(L["DutyDesk.Return.Refused"], ReturnProblem, L["DutyDesk.Return.Refused.Next"], MessageSeverity.Error), L["DutyDesk.Return.Refused"], row.Line.IndentNumber);
        }
        else
        {
            AnnounceInline(UserMessage.Success(L.Format("DutyDesk.Returned", row.Line.PersonName), L["DutyDesk.Returned.Detail"]), L.Format("DutyDesk.Returned", row.Line.PersonName), row.Line.IndentNumber);
            ReturnSerial = ReturnQuantity = ConditionRemarks = null;
            SelectedCondition = Conditions[0];
        }

        await LoadSafelyAsync(ct);
    }

    /// <summary>Soldier transferred or sick mid-duty: records an interim handover of the selected outstanding item (it stays out on duty).</summary>
    [RelayCommand]
    private async Task HandoverAsync(CancellationToken ct)
    {
        ReturnProblem = null;
        if (SelectedOut is not { } row || SelectedSoldier is null || string.IsNullOrWhiteSpace(Reason))
        {
            ReturnProblem = L["DutyDesk.Problem.Handover"];
            return;
        }

        if (await RunActionAsync(() => Api.RecordDutyHandoverAsync(new RecordDutyHandover(row.Line.Id, SelectedSoldier.PersonId, Reason.Trim()), ct)))
        {
            AnnounceInline(UserMessage.Success(L.Format("DutyDesk.HandedOver", SelectedSoldier.FullName), L["DutyDesk.HandedOver.Detail"]), L.Format("DutyDesk.HandedOver", SelectedSoldier.FullName), row.Line.IndentNumber);
            Reason = null;
            await LoadSafelyAsync(ct);
        }
    }

    /// <summary>A damaged return: opens the defect and the maintenance case under the signed-in user's maintenance permission.</summary>
    [RelayCommand]
    private async Task ReportDefectAsync(CancellationToken ct)
    {
        Problem = null;
        if (SelectedDamaged is not { } row)
        {
            Problem = L["DutyDesk.Problem.SelectDamaged"];
            return;
        }

        if (string.IsNullOrWhiteSpace(DefectText))
        {
            Problem = L["DutyDesk.Problem.Defect"];
            return;
        }

        if (await RunActionAsync(() => Api.ReportDutyDefectAsync(row.Line.Id, DefectText.Trim(), ct)))
        {
            AnnounceInline(UserMessage.Success(L.Format("DutyDesk.DefectReported", row.Serial), L["DutyDesk.DefectReported.Detail"]), L.Format("DutyDesk.DefectReported", row.Serial), row.Line.IndentNumber);
            DefectText = null;
            await LoadSafelyAsync(ct);
        }
    }
}

/// <summary>
/// W2 steps 4 and 6, Kote JCO: counter-checks the serial the Kote NCO prepared (issue) or received (return) against the item in hand, approves or
/// rejects each line with a reason, verifies interim handovers and runs the not-returned check. The API refuses the person who prepared the line.
/// </summary>
public sealed partial class DutyVerificationViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.DutyVerification";

    public override string GroupKey => "Nav.Group.Demands";

    public override string? SubtitleKey => "DutyVerify.Subtitle";

    public ObservableCollection<DutyIssueRow> Pending { get; } = [];

    public ObservableCollection<DutyIssueRow> Out { get; } = [];

    public ObservableCollection<DutyHandoverView> Handovers { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(IsIssueStep), nameof(IsReturnStep), nameof(NeedsScan), nameof(CanVerify), nameof(CanReject), nameof(VerifyHint))]
    public partial DutyIssueRow? Selected { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedHandover))]
    public partial DutyHandoverView? SelectedHandover { get; set; }

    public bool HasSelectedHandover => SelectedHandover is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanVerify), nameof(VerifyHint))]
    public partial string? Scanned { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanReject), nameof(VerifyHint))]
    public partial string? Remarks { get; set; }

    [ObservableProperty]
    public partial string? Problem { get; set; }

    [ObservableProperty]
    public partial string? Detail { get; set; }

    [ObservableProperty]
    public partial string? CheckResult { get; set; }

    public bool HasSelection => Selected is not null;

    [ObservableProperty]
    public partial bool HasPending { get; set; }

    [ObservableProperty]
    public partial bool HasHandovers { get; set; }

    [ObservableProperty]
    public partial string OutHeader { get; set; } = string.Empty;

    /// <summary>A serialized item is checked by typing its serial: Verify stays off until it is typed.</summary>
    public bool NeedsScan => Selected is { Line.SerialNumber: not null };

    public bool CanVerify => Selected is not null && (!NeedsScan || !string.IsNullOrWhiteSpace(Scanned));

    public bool CanReject => Selected is not null && !string.IsNullOrWhiteSpace(Remarks);

    /// <summary>Tells the user what is still missing, in place of a button that silently does nothing.</summary>
    public string? VerifyHint => Selected is null ? null
        : !CanVerify ? L["DutyVerify.Hint.Serial"]
        : !CanReject ? L["DutyVerify.Hint.Reject"]
        : null;

    public bool IsIssueStep => Selected?.Line.StatusCode == "PREPARED";

    public bool IsReturnStep => Selected?.Line.StatusCode == "RETURN_PREPARED";

    partial void OnSelectedChanged(DutyIssueRow? value)
    {
        Detail = value is null ? null : DutyText.Describe(value.Line);
        Scanned = Remarks = Problem = null;
    }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var lines = (await Api.DutyIssueLinesAsync(UnitId, "PREPARED,VERIFIED,ISSUED,HANDED_OVER,RETURN_PREPARED", ct)).Where(l => !l.IsDirect).ToList();
        var selected = Selected?.Line.Id;
        Pending.Clear();
        Out.Clear();
        foreach (var l in lines.Select(l => new DutyIssueRow(l)))
        {
            if (l.Line.StatusCode is "PREPARED" or "RETURN_PREPARED")
            {
                Pending.Add(l);
            }
            else if (l.Line.StatusCode is "ISSUED" or "HANDED_OVER" or "VERIFIED")
            {
                Out.Add(l);
            }
        }

        Handovers.Clear();
        foreach (var h in (await Api.DutyHandoversAsync(UnitId, ct)).Where(h => h.VerifiedAt is null))
        {
            Handovers.Add(h);
        }

        Selected = (selected is { } id ? Pending.FirstOrDefault(p => p.Line.Id == id) : null) ?? Pending.FirstOrDefault();
        HasPending = Pending.Count > 0;
        HasHandovers = Handovers.Count > 0;
        OutHeader = L.Format("DutyVerify.OutHeader", Out.Count);
        return true;
    }

    private async Task DecideAsync(bool approve, CancellationToken ct)
    {
        Problem = null;
        if (Selected is not { } row)
        {
            Problem = L["DutyVerify.Problem.Select"];
            return;
        }

        if (!approve && string.IsNullOrWhiteSpace(Remarks))
        {
            Problem = L["Duty.Problem.Reason"];
            return;
        }

        var request = new VerifyDutyLineRequest(approve, string.IsNullOrWhiteSpace(Scanned) ? null : Scanned.Trim(), string.IsNullOrWhiteSpace(Remarks) ? null : Remarks.Trim());
        CodeResponse? result = null;
        if (await RunActionAsync(async () => result = row.Line.StatusCode == "RETURN_PREPARED"
            ? await Api.VerifyDutyReturnAsync(row.Line.Id, request, ct)
            : await Api.VerifyDutyIssueAsync(row.Line.Id, request, ct)))
        {
            var key = (row.Line.StatusCode == "RETURN_PREPARED" ? "DutyVerify.Return" : "DutyVerify.Issue") + (approve ? ".Done" : ".Rejected");
            var awaiting = result?.Status == "VERIFIED-AWAITING-APPROVAL";
            AnnounceInline(UserMessage.Success(L.Format(key, row.Serial), awaiting ? L["DutyVerify.AwaitingApproval"] : L["DutyVerify.Done.Detail"]), L.Format(key, row.Serial), row.Line.IndentNumber);
            Scanned = Remarks = null;
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private Task VerifyAsync(CancellationToken ct) => DecideAsync(true, ct);

    [RelayCommand]
    private Task RejectAsync(CancellationToken ct) => DecideAsync(false, ct);

    [RelayCommand]
    private async Task VerifyHandoverAsync(CancellationToken ct)
    {
        Problem = null;
        if (SelectedHandover is not { } handover)
        {
            Problem = L["DutyVerify.Problem.SelectHandover"];
            return;
        }

        if (await RunActionAsync(() => Api.VerifyDutyHandoverAsync(handover.Id, ct)))
        {
            AnnounceInline(UserMessage.Success(L.Format("DutyVerify.HandoverDone", handover.ToPersonName), L["DutyVerify.Done.Detail"]), L.Format("DutyVerify.HandoverDone", handover.ToPersonName), handover.IndentNumber);
            await LoadSafelyAsync(ct);
        }
    }

    /// <summary>Alerts the Kote JCO, then the Company Commander and the Quartermaster, about items not back by the configured cut-off; says so when no cut-off is configured.</summary>
    [RelayCommand]
    private async Task RunCheckAsync(CancellationToken ct)
    {
        DutyEscalationResult? result = null;
        if (await RunActionAsync(async () => result = await Api.RunDutyOverdueCheckAsync(UnitId, ct)))
        {
            CheckResult = result!.Configured
                ? L.Format("DutyVerify.Check.Result", result.Overdue, result.NotifiedJco, result.NotifiedCommander, result.NotifiedQuartermaster)
                : L["DutyVerify.Check.NotConfigured"];
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task PrintOutstandingAsync()
    {
        string? path = null;
        if (await RunActionAsync(async () => path = await DutyText.DownloadAsync(Api, "outstanding", UnitId, null, null, "outstanding", CancellationToken.None)))
        {
            Dialogs.OpenFile(path!);
        }
    }
}

/// <summary>One figure of the day-close summary (a tile): label, value, and whether it deserves attention.</summary>
public sealed record DayStat(string Label, int Value, bool Warn)
{
    public bool IsWarn => Warn && Value > 0;
}

/// <summary>One line of the day-close sheet with the disposition the Kote JCO chose for it, and a plain verdict on what it still needs.</summary>
public sealed partial class DayCloseRow(DutyDayCloseLine entry) : ObservableObject
{
    public DutyDayCloseLine Entry { get; } = entry;

    public DutyIssueRow Row { get; } = new(entry.Line);

    public string Item => Row.Line.SerialNumber is { } s ? $"{Row.Line.ItemName} ({s})" : Row.Line.ItemName;

    public string Proposed => Entry.ProposedDisposition is { } p ? Loc.Instance["DutyDisposition." + p] : "—";

    public string Blocking => Entry.BlockingReason ?? string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Chosen), nameof(Severity), nameof(Check), nameof(Mark))]
    public partial string? DispositionCode { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Chosen), nameof(Check))]
    public partial string? Reason { get; set; }

    public string Chosen => DispositionCode is { } d ? Loc.Instance["DutyDisposition." + d] + (string.IsNullOrWhiteSpace(Reason) ? string.Empty : " — " + Reason) : string.Empty;

    /// <summary>A damaged item that has not yet been reported to maintenance: only the Damaged tab of the duty desk can fix it.</summary>
    public bool IsDamagedUnreported => Row.Line is { ReturnConditionCode: "DEFECT_REPORTED", DefectId: null };

    /// <summary>0 = in order, 1 = needs your decision, 2 = must be fixed elsewhere first.</summary>
    public int Severity => !string.IsNullOrEmpty(Entry.BlockingReason) ? 2 : Entry.NeedsReason && DispositionCode is null ? 1 : 0;

    public string Mark => Severity switch { 2 => "✖", 1 => "●", _ => "✔" };

    /// <summary>One plain sentence about this line.</summary>
    public string Check => Severity switch
    {
        2 => Loc.Instance.Format("DutyClose.Check.Blocked", Entry.BlockingReason),
        1 => Loc.Instance["DutyClose.Check.Decide"],
        _ => DispositionCode is not null ? Loc.Instance.Format("DutyClose.Check.Decided", Chosen) : Loc.Instance["DutyClose.Check.Ok"],
    };

    /// <summary>What the Kote JCO should do about it, in one sentence.</summary>
    public string WhatToDo => Severity switch
    {
        2 when IsDamagedUnreported => Loc.Instance["DutyClose.Do.Damaged"],
        2 => Loc.Instance["DutyClose.Do.Blocked"],
        1 => Loc.Instance["DutyClose.Do.Decide"],
        _ => string.Empty,
    };

    /// <summary>The whole record in plain lines: this is the "lookup" shown when the row is clicked.</summary>
    public string Lookup
    {
        get
        {
            var t = Loc.Instance;
            var l = Row.Line;
            var lines = new List<string>
            {
                DutyText.Describe(l),
                $"{t["Duty.Col.Issued"]}: {(string.IsNullOrEmpty(Row.IssuedAtText) ? "—" : Row.IssuedAtText)} · {t["Duty.Col.Acknowledged"]}: {Row.Acknowledged}",
            };
            if (l.ReturnedAt is { } at)
            {
                lines.Add($"{t["Duty.Col.Returned"]}: {at.ToLocalTime():dd MMM, HHmm}");
            }

            if (l.HandoverToName is { } to)
            {
                lines.Add(t.Format("Duty.Flag.HandedOver", to));
            }

            if (l.DefectNumber is { } d)
            {
                lines.Add(t.Format("Duty.Flag.Defect", d));
            }

            return string.Join(Environment.NewLine, lines);
        }
    }
}

/// <summary>
/// W2 step 7, Kote JCO: the day-close sheet (issued, returned, pending acknowledgement, still out, damaged, discrepancies, cancelled), the
/// disposition and documented reason of every line that is not back, closing the day, and the printed registers and summary.
/// The API refuses to close while a line has neither a verified return, a handover, a reason nor a discrepancy; the screen says so first,
/// line by line, and keeps "Close the day" off until every line is in order.
/// </summary>
public sealed partial class DutyDayCloseViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.DutyDayClose";

    public override string GroupKey => "Nav.Group.Demands";

    public string CompanyName => UnitName;

    /// <summary>Where the day's sheet stands: recording, waiting for the JCO, approved.</summary>
    [ObservableProperty]
    public partial DutyFlowView? Flow { get; set; }

    public IReadOnlyList<DutyOption> Dispositions { get; } = new[] { "OUTSTANDING_WITH_REASON", "DISCREPANCY" }.Select(c => DutyOption.Of("DutyDisposition.", c)).ToList();

    public ObservableCollection<DayCloseRow> Rows { get; } = [];

    public ObservableCollection<DayStat> Stats { get; } = [];

    public ObservableCollection<DutyDayCloseView> Closes { get; } = [];

    [ObservableProperty]
    public partial DateTime? Day { get; set; } = DateTime.Today;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanClose), nameof(Banner), nameof(BannerIsGood))]
    public partial DutyDayCloseSheet? Sheet { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelected), nameof(NeedsDecision), nameof(IsBlocked), nameof(SelectedLookup), nameof(SelectedWhatToDo), nameof(SelectedCheck))]
    public partial DayCloseRow? Selected { get; set; }

    [ObservableProperty]
    public partial DutyOption? SelectedDisposition { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanApply))]
    public partial string? Reason { get; set; }

    [ObservableProperty]
    public partial string? Remarks { get; set; }

    [ObservableProperty]
    public partial DutyDayCloseView? SelectedClose { get; set; }

    [ObservableProperty]
    public partial string? Problem { get; set; }

    public bool HasSelected => Selected is not null;

    public bool NeedsDecision => Selected is { Severity: 1 };

    public bool IsBlocked => Selected is { Severity: 2 };

    public string SelectedLookup => Selected?.Lookup ?? string.Empty;

    public string SelectedWhatToDo => Selected?.WhatToDo ?? string.Empty;

    public string SelectedCheck => Selected?.Check ?? string.Empty;

    public bool CanApply => Selected is { Severity: 1 } && SelectedDisposition is not null && !string.IsNullOrWhiteSpace(Reason);

    private int Unresolved => Rows.Count(r => r.Severity > 0);

    /// <summary>The close is offered only when the day is open and every line is in order.</summary>
    public bool CanClose => Sheet is { AlreadyClosed: false } && Unresolved == 0;

    public bool BannerIsGood => Sheet is not null && (Sheet.AlreadyClosed || Unresolved == 0);

    public string Banner => Sheet switch
    {
        null => string.Empty,
        { AlreadyClosed: true } => L["DutyClose.AlreadyClosed"],
        _ when Unresolved == 0 => L["DutyClose.Banner.Ready"],
        _ => L.Format("DutyClose.Banner.Todo", Unresolved),
    };

    public bool HasRows => Rows.Count > 0;

    partial void OnSheetChanged(DutyDayCloseSheet? value)
    {
        Stats.Clear();
        Flow = value is null ? null : DailyFlow.Build(value.IssuedLines, value.OutstandingLines, value.AlreadyClosed);
        OnPropertyChanged(nameof(CompanyName));
        if (value is null)
        {
            return;
        }

        Stats.Add(new(L["DutyClose.Stat.Issued"], value.IssuedLines, false));
        Stats.Add(new(L["DutyClose.Stat.Returned"], value.ReturnedLines, false));
        Stats.Add(new(L["DutyClose.Stat.Out"], value.OutstandingLines, true));
        Stats.Add(new(L["DutyClose.Stat.Damaged"], value.DamagedReturns, true));
        Stats.Add(new(L["DutyClose.Stat.Waiting"], value.PendingAcknowledgements, true));
        Stats.Add(new(L["DutyClose.Stat.Discrepancies"], value.OpenDiscrepancies, true));
    }

    partial void OnSelectedChanged(DayCloseRow? value)
    {
        SelectedDisposition = value?.DispositionCode is { } code ? Dispositions.FirstOrDefault(d => d.Code == code) : Dispositions[0];
        Reason = value?.Reason;
        Problem = null;
    }

    partial void OnSelectedDispositionChanged(DutyOption? value) => OnPropertyChanged(nameof(CanApply));

    partial void OnDayChanged(DateTime? value) => _ = LoadSafelyAsync(CancellationToken.None);

    // The "select a closed day" refusal belongs to the print-summary button only; it must not outlive the choice it asked for.
    partial void OnSelectedCloseChanged(DutyDayCloseView? value) => Problem = null;

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var day = DateOnly.FromDateTime(Day ?? DateTime.Today);
        var keep = Selected?.Entry.Line.Id;
        // Decisions typed but not yet sent survive a refresh.
        var decided = Rows.Where(r => r.DispositionCode is not null).ToDictionary(r => r.Entry.Line.Id, r => (r.DispositionCode, r.Reason));
        var sheet = await Api.DutyDayCloseSheetAsync(UnitId, day, ct);
        Rows.Clear();
        foreach (var line in sheet.Lines)
        {
            var row = new DayCloseRow(line);
            if (decided.TryGetValue(line.Line.Id, out var d))
            {
                row.DispositionCode = d.DispositionCode;
                row.Reason = d.Reason;
            }

            Rows.Add(row);
        }

        Sheet = sheet;
        OnPropertyChanged(nameof(HasRows));
        OnPropertyChanged(nameof(CanClose));
        OnPropertyChanged(nameof(Banner));
        OnPropertyChanged(nameof(BannerIsGood));
        Selected = (keep is { } id ? Rows.FirstOrDefault(r => r.Entry.Line.Id == id) : null) ?? Rows.FirstOrDefault(r => r.Severity > 0) ?? Rows.FirstOrDefault();

        Closes.Clear();
        foreach (var close in await Api.DutyDayClosesAsync(UnitId, ct))
        {
            Closes.Add(close);
        }

        return true;
    }

    /// <summary>Records the chosen disposition and the documented reason on the selected line (nothing is sent until the day is closed).</summary>
    [RelayCommand]
    private void Apply()
    {
        Problem = null;
        if (Selected is not { } row || SelectedDisposition is null || string.IsNullOrWhiteSpace(Reason))
        {
            Problem = L["DutyClose.Problem.Apply"];
            return;
        }

        row.DispositionCode = SelectedDisposition.Code;
        row.Reason = Reason.Trim();
        // Show the new verdict at once: the table row, the lookup, the banner and the Close button.
        OnPropertyChanged(nameof(NeedsDecision));
        OnPropertyChanged(nameof(IsBlocked));
        OnPropertyChanged(nameof(SelectedCheck));
        OnPropertyChanged(nameof(SelectedWhatToDo));
        OnPropertyChanged(nameof(CanApply));
        OnPropertyChanged(nameof(CanClose));
        OnPropertyChanged(nameof(Banner));
        OnPropertyChanged(nameof(BannerIsGood));
        var next = Rows.FirstOrDefault(r => r.Severity > 0);
        if (next is not null)
        {
            Selected = next;
        }
        else
        {
            Selected = row;
        }
    }

    /// <summary>Takes the Kote JCO to the place that fixes a blocked line (damaged items are reported on the duty desk).</summary>
    [RelayCommand]
    private Task OpenDeskAsync() => NavigateAsync(PageKey.DutyDesk);

    [RelayCommand]
    private async Task CloseAsync(CancellationToken ct)
    {
        Problem = null;
        if (!CanClose)
        {
            Problem = Sheet is { AlreadyClosed: true } ? L["DutyClose.AlreadyClosed"] : L.Format("DutyClose.Banner.Todo", Unresolved);
            return;
        }

        var inputs = Rows.Where(r => r.DispositionCode is not null).Select(r => new DutyDispositionInput(r.Entry.Line.Id, r.DispositionCode!, r.Reason)).ToList();
        var day = DateOnly.FromDateTime(Day ?? DateTime.Today);
        if (await RunActionAsync(() => Api.CloseDutyDayAsync(new CloseDutyDay(UnitId, day, inputs, string.IsNullOrWhiteSpace(Remarks) ? null : Remarks.Trim()), ct)))
        {
            AnnounceInline(UserMessage.Success(L.Format("DutyClose.Closed", day.ToString("dd MMM yyyy", L.Culture)), L["DutyClose.Closed.Detail"]), L.Format("DutyClose.Closed", day.ToString("dd MMM yyyy", L.Culture)), null);
            Remarks = null;
            await LoadSafelyAsync(ct);
        }
    }

    /// <summary>Prints a register or summary: issue-register, return-register, outstanding, damage-summary for the chosen day, or day-close for the selected close.</summary>
    [RelayCommand]
    private async Task PrintAsync(string? kind)
    {
        if (kind is null)
        {
            return;
        }

        Problem = null;
        var day = DateOnly.FromDateTime(Day ?? DateTime.Today);
        if (kind == "day-close" && SelectedClose is null)
        {
            Problem = L["DutyClose.Problem.SelectClose"];
            return;
        }

        string? path = null;
        if (await RunActionAsync(async () => path = kind == "day-close"
            ? await DutyText.DownloadAsync(Api, kind, null, SelectedClose!.Id, null, SelectedClose.DutyDate.ToString("yyyyMMdd", CultureInfo.InvariantCulture), CancellationToken.None)
            : await DutyText.DownloadAsync(Api, kind, UnitId, null, day, day.ToString("yyyyMMdd", CultureInfo.InvariantCulture), CancellationToken.None)))
        {
            Dialogs.OpenFile(path!);
        }
    }
}
