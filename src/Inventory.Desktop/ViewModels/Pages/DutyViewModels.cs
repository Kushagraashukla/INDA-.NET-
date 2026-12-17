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

public sealed record DutyIndentRow(DutyIndentListItem Item)
{
    public string Status => Loc.Instance["DutyIndent." + Item.StatusCode];

    public string Activity => Loc.Instance["DutyActivity." + Item.ActivityTypeCode];

    public string Reason => Item.LastReason ?? string.Empty;

    public string Window => $"{Item.ExpectedIssueAt.ToLocalTime():dd MMM, HHmm}"
        + (Item.ExpectedReturnAt is { } r ? $" → {r.ToLocalTime():dd MMM, HHmm}" : $" → {Loc.Instance["Duty.NoReturnDate"]}");

    public string Progress => $"{Item.IssuedLines}/{Item.LineCount}";
}

public sealed record DutyIndentLineRow(DutyIndentLineView Line)
{
    public string Status => Loc.Instance["DutyIndentLine." + Line.StatusCode];

    public int Remaining => Math.Max(0, (Line.ApprovedQuantity ?? Line.RequestedQuantity) - Line.IssuedQuantity);

    public string Quantities => $"{Line.IssuedQuantity}/{Line.ApprovedQuantity ?? Line.RequestedQuantity}";
}

public sealed record DutyIssueRow(DutyIssueLineView Line)
{
    public string Status => Loc.Instance["DutyLine." + Line.StatusCode];

    public string Serial => Line.SerialNumber ?? (Line.LotNumber is { } lot ? $"{Loc.Instance["Duty.Lot"]} {lot}" : "—");

    public string Quantity => Line.SerialNumber is not null ? "1" : $"{Line.ReturnedQuantity}/{Line.Quantity}";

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

    public override string TitleKey => "Nav.DutyIndents";

    public override string GroupKey => "Nav.Group.Demands";

    public override string? SubtitleKey => "DutyIndent.Subtitle";

    public IReadOnlyList<DutyOption> Activities { get; } = new[] { "DUTY", "PARADE", "TRAINING" }.Select(c => DutyOption.Of("DutyActivity.", c)).ToList();

    public IReadOnlyList<ItemTypeListItem> ItemTypes => Reference.ItemTypes.Where(i => i.IsActive).OrderBy(i => i.Nomenclature, StringComparer.CurrentCultureIgnoreCase).ToList();

    public ObservableCollection<SoldierListItem> Soldiers { get; } = [];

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
    public partial SoldierListItem? SelectedSoldier { get; set; }

    [ObservableProperty]
    public partial ItemTypeListItem? SelectedItemType { get; set; }

    [ObservableProperty]
    public partial string? QuantityText { get; set; } = "1";

    [ObservableProperty]
    public partial DraftLine? SelectedDraft { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(CanSendAgain), nameof(CanCancel))]
    public partial DutyIndentRow? Selected { get; set; }

    [ObservableProperty]
    public partial DutyIssueRow? SelectedIssueLine { get; set; }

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

    partial void OnSelectedChanged(DutyIndentRow? value) => _ = LoadDetailAsync(value, CancellationToken.None);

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
        var items = await Api.DutyIndentsAsync(UnitId, ct);
        Items.Clear();
        foreach (var item in items)
        {
            Items.Add(new DutyIndentRow(item));
        }

        Selected = selectedId is { } id ? Items.FirstOrDefault(i => i.Item.Id == id) : null;
    }

    [RelayCommand]
    private async Task SearchSoldiersAsync(CancellationToken ct)
    {
        var soldiers = await Api.DutySoldiersAsync(UnitId, Search, ct);
        Soldiers.Clear();
        foreach (var s in soldiers)
        {
            Soldiers.Add(s);
        }
    }

    private async Task LoadDetailAsync(DutyIndentRow? row, CancellationToken ct)
    {
        History.Clear();
        Lines.Clear();
        IssueLines.Clear();
        DetailSummary = null;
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

            var l = L;
            DetailSummary = string.Join(Environment.NewLine, new[]
            {
                $"{detail.Item.IndentNumber} — {row.Status} · {row.Activity} · {detail.Item.DutyReference}",
                $"{l["Duty.Window"]}: {row.Window}",
                detail.Item.LastReason is { Length: > 0 } reason ? $"{l["Hav.Col.Reason"]}: {reason}" : null,
                detail.AuthorityReference is { Length: > 0 } auth ? $"{l["Duty.Authority"]}: {auth}" : null,
            }.Where(x => x is not null));
        }
        catch (ApiException ex)
        {
            Problem = ex.Message;
        }
    }

    [RelayCommand]
    private void AddLine()
    {
        Problem = null;
        if (SelectedSoldier is null || SelectedItemType is null || !int.TryParse(QuantityText, NumberStyles.None, CultureInfo.InvariantCulture, out var quantity) || quantity < 1)
        {
            Problem = L["DutyIndent.Problem.Line"];
            return;
        }

        Draft.Add(new DraftLine(SelectedItemType, SelectedSoldier, quantity));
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
            Announce(UserMessage.Success(L.Format("DutyIndent.Raised", saved.IndentNumber), detail), L.Format("DutyIndent.Raised", saved.IndentNumber), saved.IndentNumber);
            _attempt = Guid.NewGuid().ToString("N");
            Draft.Clear();
            DutyReference = Remarks = null;
            OnPropertyChanged(nameof(HasDraft));
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task SendAgainAsync(CancellationToken ct)
    {
        if (Selected is { } row && await RunActionAsync(() => Api.SubmitDutyIndentAsync(row.Item.Id, ct, Guid.NewGuid().ToString("N"))))
        {
            Announce(UserMessage.Success(L.Format("DutyIndent.Resent", row.Item.IndentNumber), L["DutyIndent.Raised.Detail"]), L.Format("DutyIndent.Resent", row.Item.IndentNumber), row.Item.IndentNumber);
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
            Announce(UserMessage.Success(L.Format("DutyIndent.Cancelled", row.Item.IndentNumber), L["DutyIndent.Cancelled.Detail"]), L.Format("DutyIndent.Cancelled", row.Item.IndentNumber), row.Item.IndentNumber);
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
            Announce(UserMessage.Success(L.Format("Duty.Acknowledged", line.Line.PersonName), L["Duty.Acknowledged.Detail"]), L.Format("Duty.Acknowledged", line.Line.PersonName), line.Line.IndentNumber);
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
    [NotifyPropertyChangedFor(nameof(IsLot), nameof(CanPrepare))]
    public partial DutyIndentLineRow? SelectedLine { get; set; }

    [ObservableProperty]
    public partial DutyAvailableSerial? SelectedSerial { get; set; }

    [ObservableProperty]
    public partial DutyAvailableLot? SelectedLot { get; set; }

    [ObservableProperty]
    public partial string? LotQuantity { get; set; }

    [ObservableProperty]
    public partial StoreListItem? SelectedStore { get; set; }

    /// <summary>Stores of the working unit, for items that are issued by quantity without a lot.</summary>
    public IReadOnlyList<StoreListItem> Stores => Reference.Stores;

    [ObservableProperty]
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
    public partial DutyIssueRow? SelectedDamaged { get; set; }

    [ObservableProperty]
    public partial string? DefectText { get; set; }

    [ObservableProperty]
    public partial string? Problem { get; set; }

    [ObservableProperty]
    public partial string? ReturnProblem { get; set; }

    [ObservableProperty]
    public partial string? OutDetail { get; set; }

    public bool HasIndent => SelectedIndent is not null;

    public bool IsLot => SelectedLine is { Line.IsSerialized: false };

    public bool CanPrepare => SelectedLine is { Remaining: > 0 };

    public bool CanReportDefect => Session.Can(Capability.MaintenanceRecord);

    public bool CanIssue => Session.Can(Capability.DutyIssue);

    partial void OnSelectedIndentChanged(DutyIndentRow? value) => _ = LoadIndentAsync(value, CancellationToken.None);

    partial void OnSelectedLineChanged(DutyIndentLineRow? value) => _ = LoadAvailableAsync(value, CancellationToken.None);

    partial void OnSelectedOutChanged(DutyIssueRow? value) => OutDetail = value is null ? null : DutyText.Describe(value.Line);

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        SelectedCondition ??= Conditions[0];
        var selected = SelectedIndent?.Item.Id;
        var indents = await Api.DutyIndentsAsync(UnitId, ct);
        Approved.Clear();
        foreach (var i in indents.Where(i => i.StatusCode == "APPROVED"))
        {
            Approved.Add(new DutyIndentRow(i));
        }

        var lines = await Api.DutyIssueLinesAsync(UnitId, "PREPARED,VERIFIED,ISSUED,HANDED_OVER,RETURN_PREPARED,RETURNED", ct);
        Waiting.Clear();
        Out.Clear();
        Damaged.Clear();
        foreach (var l in lines.Select(l => new DutyIssueRow(l)))
        {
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

        await SearchSoldiersAsync(ct);
        SelectedIndent = selected is { } id ? Approved.FirstOrDefault(i => i.Item.Id == id) : null;
        return true;
    }

    [RelayCommand]
    private async Task SearchSoldiersAsync(CancellationToken ct)
    {
        var soldiers = await Api.DutySoldiersAsync(UnitId, Search, ct);
        Soldiers.Clear();
        foreach (var s in soldiers)
        {
            Soldiers.Add(s);
        }
    }

    private async Task LoadIndentAsync(DutyIndentRow? row, CancellationToken ct)
    {
        Lines.Clear();
        Serials.Clear();
        Lots.Clear();
        SelectedLine = null;
        if (row is null)
        {
            return;
        }

        try
        {
            var detail = await Api.DutyIndentAsync(row.Item.Id, ct);
            foreach (var line in detail.Lines)
            {
                Lines.Add(new DutyIndentLineRow(line));
            }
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
            Announce(UserMessage.Success(L.Format("DutyDesk.Prepared", line.Line.PersonName), L["DutyDesk.Prepared.Detail"]), L.Format("DutyDesk.Prepared", line.Line.PersonName), indent.Item.IndentNumber);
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

        if (string.IsNullOrWhiteSpace(Reason))
        {
            Problem = L["Duty.Problem.Reason"];
            return;
        }

        if (await RunActionAsync(() => Api.CancelDutyIndentLineAsync(line.Line.Id, Reason.Trim(), ct)))
        {
            Announce(UserMessage.Success(L.Format("DutyDesk.LineCancelled", line.Line.PersonName), L["DutyDesk.LineCancelled.Detail"]), L.Format("DutyDesk.LineCancelled", line.Line.PersonName), null);
            Reason = null;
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
            Announce(new UserMessage(L["DutyDesk.Return.Refused"], ReturnProblem, L["DutyDesk.Return.Refused.Next"], MessageSeverity.Error), L["DutyDesk.Return.Refused"], row.Line.IndentNumber);
        }
        else
        {
            Announce(UserMessage.Success(L.Format("DutyDesk.Returned", row.Line.PersonName), L["DutyDesk.Returned.Detail"]), L.Format("DutyDesk.Returned", row.Line.PersonName), row.Line.IndentNumber);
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
            Announce(UserMessage.Success(L.Format("DutyDesk.HandedOver", SelectedSoldier.FullName), L["DutyDesk.HandedOver.Detail"]), L.Format("DutyDesk.HandedOver", SelectedSoldier.FullName), row.Line.IndentNumber);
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
            Announce(UserMessage.Success(L.Format("DutyDesk.DefectReported", row.Serial), L["DutyDesk.DefectReported.Detail"]), L.Format("DutyDesk.DefectReported", row.Serial), row.Line.IndentNumber);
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
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(IsIssueStep), nameof(IsReturnStep))]
    public partial DutyIssueRow? Selected { get; set; }

    [ObservableProperty]
    public partial DutyHandoverView? SelectedHandover { get; set; }

    [ObservableProperty]
    public partial string? Scanned { get; set; }

    [ObservableProperty]
    public partial string? Remarks { get; set; }

    [ObservableProperty]
    public partial string? Problem { get; set; }

    [ObservableProperty]
    public partial string? Detail { get; set; }

    [ObservableProperty]
    public partial string? CheckResult { get; set; }

    public bool HasSelection => Selected is not null;

    public bool IsIssueStep => Selected?.Line.StatusCode == "PREPARED";

    public bool IsReturnStep => Selected?.Line.StatusCode == "RETURN_PREPARED";

    partial void OnSelectedChanged(DutyIssueRow? value) => Detail = value is null ? null : DutyText.Describe(value.Line);

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var lines = await Api.DutyIssueLinesAsync(UnitId, "PREPARED,VERIFIED,ISSUED,HANDED_OVER,RETURN_PREPARED", ct);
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

        Selected = selected is { } id ? Pending.FirstOrDefault(p => p.Line.Id == id) : null;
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
            Announce(UserMessage.Success(L.Format(key, row.Serial), awaiting ? L["DutyVerify.AwaitingApproval"] : L["DutyVerify.Done.Detail"]), L.Format(key, row.Serial), row.Line.IndentNumber);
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
            Announce(UserMessage.Success(L.Format("DutyVerify.HandoverDone", handover.ToPersonName), L["DutyVerify.Done.Detail"]), L.Format("DutyVerify.HandoverDone", handover.ToPersonName), handover.IndentNumber);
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

/// <summary>One line of the day-close sheet with the disposition the Kote JCO chose for it.</summary>
public sealed partial class DayCloseRow(DutyDayCloseLine entry) : ObservableObject
{
    public DutyDayCloseLine Entry { get; } = entry;

    public DutyIssueRow Row { get; } = new(entry.Line);

    public string Proposed => Entry.ProposedDisposition is { } p ? Loc.Instance["DutyDisposition." + p] : "—";

    public string Blocking => Entry.BlockingReason ?? string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Chosen))]
    public partial string? DispositionCode { get; set; }

    [ObservableProperty]
    public partial string? Reason { get; set; }

    public string Chosen => DispositionCode is { } d ? Loc.Instance["DutyDisposition." + d] + (string.IsNullOrWhiteSpace(Reason) ? string.Empty : " — " + Reason) : string.Empty;
}

/// <summary>
/// W2 step 7, Kote JCO: the day-close sheet (issued, returned, pending acknowledgement, still out, damaged, discrepancies, cancelled), the
/// disposition and documented reason of every line that is not back, closing the day, and the printed registers and summary.
/// The API refuses to close while a line has neither a verified return, a handover, a reason nor a discrepancy.
/// </summary>
public sealed partial class DutyDayCloseViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.DutyDayClose";

    public override string GroupKey => "Nav.Group.Demands";

    public override string? SubtitleKey => "DutyClose.Subtitle";

    public IReadOnlyList<DutyOption> Dispositions { get; } = new[] { "OUTSTANDING_WITH_REASON", "DISCREPANCY" }.Select(c => DutyOption.Of("DutyDisposition.", c)).ToList();

    public ObservableCollection<DayCloseRow> Rows { get; } = [];

    public ObservableCollection<DutyDayCloseView> Closes { get; } = [];

    [ObservableProperty]
    public partial DateTime? Day { get; set; } = DateTime.Today;

    [ObservableProperty]
    public partial DutyDayCloseSheet? Sheet { get; set; }

    [ObservableProperty]
    public partial DayCloseRow? Selected { get; set; }

    [ObservableProperty]
    public partial DutyOption? SelectedDisposition { get; set; }

    [ObservableProperty]
    public partial string? Reason { get; set; }

    [ObservableProperty]
    public partial string? Remarks { get; set; }

    [ObservableProperty]
    public partial DutyDayCloseView? SelectedClose { get; set; }

    [ObservableProperty]
    public partial string? Problem { get; set; }

    [ObservableProperty]
    public partial string? Summary { get; set; }

    public bool CanClose => Sheet is { AlreadyClosed: false };

    partial void OnSheetChanged(DutyDayCloseSheet? value)
    {
        OnPropertyChanged(nameof(CanClose));
        Summary = value is null ? null : string.Join(Environment.NewLine, new[]
        {
            L.Format("DutyClose.Summary.Counts", value.ApprovedIndents, value.IssuedLines, value.ReturnedLines, value.PendingAcknowledgements),
            L.Format("DutyClose.Summary.Open", value.OutstandingLines, value.DamagedReturns, value.OpenDiscrepancies, value.CancelledLines),
            L.Format("DutyClose.Summary.Needs", value.LinesNeedingReason, value.BlockedLines),
            value.AlreadyClosed ? L["DutyClose.AlreadyClosed"] : null,
            value.CutoffConfigured ? null : L["DutyClose.CutoffNotConfigured"],
        }.Where(x => x is not null));
    }

    partial void OnSelectedChanged(DayCloseRow? value)
    {
        SelectedDisposition = value?.DispositionCode is { } code ? Dispositions.FirstOrDefault(d => d.Code == code) : null;
        Reason = value?.Reason;
    }

    partial void OnDayChanged(DateTime? value) => _ = LoadSafelyAsync(CancellationToken.None);

    // The "select a closed day" refusal belongs to the print-summary button only; it must not outlive the choice it asked for.
    partial void OnSelectedCloseChanged(DutyDayCloseView? value) => Problem = null;

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var day = DateOnly.FromDateTime(Day ?? DateTime.Today);
        Sheet = await Api.DutyDayCloseSheetAsync(UnitId, day, ct);
        Rows.Clear();
        foreach (var line in Sheet.Lines)
        {
            Rows.Add(new DayCloseRow(line));
        }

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
        OnPropertyChanged(nameof(Rows));
    }

    [RelayCommand]
    private async Task CloseAsync(CancellationToken ct)
    {
        Problem = null;
        var inputs = Rows.Where(r => r.DispositionCode is not null).Select(r => new DutyDispositionInput(r.Entry.Line.Id, r.DispositionCode!, r.Reason)).ToList();
        var day = DateOnly.FromDateTime(Day ?? DateTime.Today);
        if (await RunActionAsync(() => Api.CloseDutyDayAsync(new CloseDutyDay(UnitId, day, inputs, string.IsNullOrWhiteSpace(Remarks) ? null : Remarks.Trim()), ct)))
        {
            Announce(UserMessage.Success(L.Format("DutyClose.Closed", day.ToString("dd MMM yyyy", L.Culture)), L["DutyClose.Closed.Detail"]), L.Format("DutyClose.Closed", day.ToString("dd MMM yyyy", L.Culture)), null);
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
