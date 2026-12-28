using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Localization;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

/// <summary>
/// The company's daily sheet as a process bar: recording by the Company NCO, the Company JCO's approval, approved. Derived from the sheet
/// itself: once every weapon issued that day is back (or the day is approved) the sheet is ready for the JCO. There is no extra status.
/// </summary>
public static class DailyFlow
{
    public static DutyFlowView Build(int issued, int stillOut, bool approved)
    {
        var l = Loc.Instance;
        var current = approved ? 3 : issued > 0 && stillOut == 0 ? 1 : 0;
        string[] keys = ["Recording", "Review", "Approved"];
        var steps = keys.Select((k, i) => new StageStep(l["DailyFlow." + k], i < current ? "Done" : i == current ? "Current" : "Upcoming")).ToList();
        return new DutyFlowView(steps, null);
    }

    /// <summary>The local calendar day an instant falls on.</summary>
    public static bool On(DateTime? utc, DateOnly day) => utc is { } t && DateOnly.FromDateTime(t.ToLocalTime()) == day;

    /// <summary>The lines that belong to the sheet of <paramref name="day"/>: issued, returned or prepared on that day.</summary>
    public static List<DutyIssueRow> ForDay(IEnumerable<DutyIssueLineView> lines, DateOnly day) => lines
        .Where(l => On(l.IssuedAt, day) || On(l.ReturnedAt, day) || (l.IssuedAt is null && On(l.PreparedAt, day) && l.StatusCode is not ("REJECTED" or "CANCELLED")))
        .OrderBy(l => l.IssuedAt ?? l.PreparedAt).Select(l => new DutyIssueRow(l)).ToList();

    public static bool NeedsAttention(DutyIssueLineView l) =>
        l.IsOverdue || l.MismatchCount > 0 || l.ReturnConditionCode == "DEFECT_REPORTED" || l.DiscrepancyNumber is not null;
}

/// <summary>
/// Company NCO (W2): issues weapons to the company's soldiers and takes them back, all day, without anyone approving each transaction.
/// The stock moves at once; the Company JCO approves the consolidated day sheet at the end of the day. A soldier outside the company, a
/// weapon that is out or unserviceable, and a wrong serial at takeback are all refused by the API.
/// </summary>
public sealed partial class DailyIssueViewModel(PageContext context) : PageViewModel(context)
{
    private static readonly string[] Statuses = ["PREPARED", "VERIFIED", "ISSUED", "HANDED_OVER", "RETURN_PREPARED", "RETURNED"];

    private List<DutyIssueLineView> _lines = [];

    public override string TitleKey => "Nav.DailyIssue";

    public override string GroupKey => "Nav.Group.Demands";

    public string CompanyName => UnitName;

    public string TodayText => DateTime.Today.ToString("dddd, dd MMM yyyy", L.Culture);

    public IReadOnlyList<DutyOption> Conditions { get; } = new[] { "SERVICEABLE", "DEFECT_REPORTED" }.Select(c => DutyOption.Of("DutyCondition.", c)).ToList();

    public IReadOnlyList<ItemTypeListItem> ItemTypes => Reference.ItemTypes
        .Where(i => i.IsActive && i.TrackingModeCode == "SERIALIZED" && CategoryModes.Resolve(Reference.Categories, i.CategoryId) != "TEAM")
        .OrderBy(i => i.Nomenclature, StringComparer.CurrentCultureIgnoreCase).ToList();

    public ObservableCollection<SoldierListItem> Soldiers { get; } = [];

    public ObservableCollection<DutyAvailableSerial> Serials { get; } = [];

    public ObservableCollection<DutyIssueRow> OutLines { get; } = [];

    public ObservableCollection<DutyIssueRow> TodayLines { get; } = [];

    public ObservableCollection<DutyDayCloseView> Closes { get; } = [];

    public ObservableCollection<DayStat> Stats { get; } = [];

    [ObservableProperty]
    public partial DutyFlowView? Flow { get; set; }

    /// <summary>0 issue, 1 takeback, 2 today's transactions, 3 history.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowIssue), nameof(ShowTakeback), nameof(ShowToday), nameof(ShowHistory))]
    public partial int Section { get; set; }

    public bool ShowIssue => Section == 0;

    public bool ShowTakeback => Section == 1;

    public bool ShowToday => Section == 2;

    public bool ShowHistory => Section == 3;

    [ObservableProperty]
    public partial string TakebackTabText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string TodayTabText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? Search { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IssueTitle), nameof(CanIssue))]
    public partial SoldierListItem? SelectedSoldier { get; set; }

    [ObservableProperty]
    public partial ItemTypeListItem? SelectedItemType { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanIssue))]
    public partial DutyAvailableSerial? SelectedSerial { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOutSelection), nameof(CanTakeBack), nameof(TakebackTitle))]
    public partial DutyIssueRow? SelectedOut { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanTakeBack))]
    public partial string? ReturnedSerial { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDamaged), nameof(CanTakeBack))]
    public partial DutyOption? SelectedCondition { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanTakeBack))]
    public partial string? ConditionRemarks { get; set; }

    [ObservableProperty]
    public partial DutyDayCloseView? SelectedClose { get; set; }

    [ObservableProperty]
    public partial string? Problem { get; set; }

    public string IssueTitle => SelectedSoldier is { } s ? L.Format("DailyIssue.IssueTo", s.FullName) : L["DailyIssue.ChooseSoldier"];

    public bool CanIssue => SelectedSoldier is not null && SelectedSerial is not null;

    public bool HasOutSelection => SelectedOut is not null;

    public string TakebackTitle => SelectedOut is { } o ? L.Format("DailyIssue.TakebackFrom", o.Line.PersonName) : L["DailyIssue.ChooseOut"];

    public bool IsDamaged => SelectedCondition?.Code == "DEFECT_REPORTED";

    public bool CanTakeBack => SelectedOut is not null && !string.IsNullOrWhiteSpace(ReturnedSerial) && (!IsDamaged || !string.IsNullOrWhiteSpace(ConditionRemarks));

    partial void OnSelectedItemTypeChanged(ItemTypeListItem? value) => _ = LoadSerialsAsync(value);

    private async Task LoadSerialsAsync(ItemTypeListItem? type)
    {
        Serials.Clear();
        SelectedSerial = null;
        if (type is null)
        {
            return;
        }

        try
        {
            foreach (var s in (await Api.DutyAvailableForUnitAsync(UnitId, type.Id, CancellationToken.None)).Serials)
            {
                Serials.Add(s);
            }
        }
        catch (ApiException ex)
        {
            Problem = ex.Message;
        }
    }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        OnPropertyChanged(nameof(CompanyName));
        SelectedCondition ??= Conditions[0];
        _lines = (await Api.DutyIssueLinesAsync(UnitId, string.Join(',', Statuses), ct)).ToList();
        Soldiers.Clear();
        foreach (var s in await Api.DutySoldiersAsync(UnitId, Search, ct))
        {
            Soldiers.Add(s);
        }

        var today = DateOnly.FromDateTime(DateTime.Today);
        var day = DailyFlow.ForDay(_lines, today);
        TodayLines.Clear();
        foreach (var row in day)
        {
            TodayLines.Add(row);
        }

        var keep = SelectedOut?.Line.Id;
        OutLines.Clear();
        foreach (var l in _lines.Where(l => l.IsDirect && l.StatusCode is "ISSUED" or "HANDED_OVER").OrderBy(l => l.IssuedAt))
        {
            OutLines.Add(new DutyIssueRow(l));
        }

        SelectedOut = keep is { } id ? OutLines.FirstOrDefault(r => r.Line.Id == id) : null;

        Closes.Clear();
        var closes = await Api.DutyDayClosesAsync(UnitId, ct);
        foreach (var c in closes.OrderByDescending(c => c.DutyDate))
        {
            Closes.Add(c);
        }

        var issued = day.Count(r => r.Line.IssuedAt is not null);
        var returned = day.Count(r => r.Line.StatusCode == "RETURNED");
        var stillOut = day.Count(r => DutyIssueStatuses.IsOutStatus(r.Line.StatusCode));
        Stats.Clear();
        Stats.Add(new(L["DailyIssue.Stat.Issued"], issued, false));
        Stats.Add(new(L["DailyIssue.Stat.Returned"], returned, false));
        Stats.Add(new(L["DailyIssue.Stat.Out"], stillOut, true));
        Flow = DailyFlow.Build(issued, stillOut, closes.Any(c => c.DutyDate == today));
        TakebackTabText = L.Format("DailyIssue.Tab.Takeback", OutLines.Count);
        TodayTabText = L.Format("DailyIssue.Tab.Today", day.Count);
        return true;
    }

    [RelayCommand]
    private void OpenSection(string? section)
    {
        Problem = null;
        Section = int.TryParse(section, NumberStyles.None, CultureInfo.InvariantCulture, out var s) ? s : 0;
    }

    [RelayCommand]
    private Task SearchSoldiersAsync(CancellationToken ct) => LoadSafelyAsync(ct);

    [RelayCommand]
    private async Task IssueAsync(CancellationToken ct)
    {
        Problem = null;
        if (SelectedSoldier is not { } soldier || SelectedItemType is not { } type || SelectedSerial is not { } serial)
        {
            Problem = L["DailyIssue.Problem.Issue"];
            return;
        }

        if (await RunActionAsync(() => Api.DirectDutyIssueAsync(
                new DirectDutyIssue(UnitId, soldier.PersonId, type.Id, serial.StoreId, serial.SerializedItemId), ct, Guid.NewGuid().ToString("N"))))
        {
            Announce(UserMessage.Success(L.Format("DailyIssue.Issued", serial.SerialNumber, soldier.FullName), L["DailyIssue.Issued.Detail"]), L.Format("DailyIssue.Issued", serial.SerialNumber, soldier.FullName), serial.SerialNumber);
            SelectedItemType = null;
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task TakeBackAsync(CancellationToken ct)
    {
        Problem = null;
        if (SelectedOut is not { } row || SelectedCondition is null || !CanTakeBack)
        {
            Problem = L["DailyIssue.Problem.Takeback"];
            return;
        }

        DutyReturnOutcome? outcome = null;
        if (!await RunActionAsync(async () => outcome = await Api.DirectDutyReturnAsync(
                new DirectDutyReturn(row.Line.Id, ReturnedSerial!.Trim(), null, SelectedCondition.Code, string.IsNullOrWhiteSpace(ConditionRemarks) ? null : ConditionRemarks.Trim()), ct)))
        {
            return;
        }

        if (outcome is { Accepted: false })
        {
            Problem = outcome.Message;
            return;
        }

        Announce(UserMessage.Success(L.Format("DailyIssue.TakenBack", row.Line.PersonName), L["DailyIssue.TakenBack.Detail"]), L.Format("DailyIssue.TakenBack", row.Line.PersonName), row.Serial);
        ReturnedSerial = null;
        ConditionRemarks = null;
        SelectedCondition = Conditions[0];
        await LoadSafelyAsync(ct);
    }

    /// <summary>Prints the company's sheet: today's, or the day chosen in the history list.</summary>
    [RelayCommand]
    private async Task PrintSheetAsync(string? which)
    {
        var day = which == "history" && SelectedClose is { } c ? c.DutyDate : DateOnly.FromDateTime(DateTime.Today);
        string? path = null;
        if (await RunActionAsync(async () => path = await DutyText.DownloadAsync(Api, "daily-sheet", UnitId, null, day, day.ToString("yyyyMMdd", CultureInfo.InvariantCulture), CancellationToken.None)))
        {
            Dialogs.OpenFile(path!);
        }
    }
}

/// <summary>One company's day in the battalion overview.</summary>
public sealed record CompanyDayRow(Guid UnitId, string Company, int Issued, int Returned, int StillOut, int Exceptions, string Sheet, bool Approved, string? ApprovedBy);

/// <summary>
/// Quartermaster, Company Commander, CO, 2IC and other authorities (W2, view-only): every company's issue and return activity for a day,
/// whether the Company JCO has approved the sheet, and the individual transactions. Nothing on this page changes any record; what each
/// reader sees is decided by the API from their own grants.
/// </summary>
public sealed partial class DailyActivityViewModel(PageContext context) : PageViewModel(context)
{
    private static readonly string[] Statuses = ["PREPARED", "VERIFIED", "ISSUED", "HANDED_OVER", "RETURN_PREPARED", "RETURNED"];

    private readonly Dictionary<Guid, List<DutyIssueRow>> _byCompany = [];

    public override string TitleKey => "Nav.DailyActivity";

    public override string GroupKey => "Nav.Group.Demands";

    public ObservableCollection<CompanyDayRow> Companies { get; } = [];

    public ObservableCollection<DutyIssueRow> Transactions { get; } = [];

    public ObservableCollection<DayStat> Stats { get; } = [];

    [ObservableProperty]
    public partial DateTime? Day { get; set; } = DateTime.Today;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(SelectedTitle))]
    public partial CompanyDayRow? Selected { get; set; }

    [ObservableProperty]
    public partial string? Search { get; set; }

    [ObservableProperty]
    public partial DutyFlowView? Flow { get; set; }

    public bool HasSelection => Selected is not null;

    public string SelectedTitle => Selected is { } s ? L.Format("DailyActivity.Of", s.Company) : string.Empty;

    partial void OnDayChanged(DateTime? value) => _ = LoadSafelyAsync(CancellationToken.None);

    partial void OnSelectedChanged(CompanyDayRow? value) => ShowTransactions();

    partial void OnSearchChanged(string? value) => ShowTransactions();

    private void ShowTransactions()
    {
        Transactions.Clear();
        if (Selected is not { } s || !_byCompany.TryGetValue(s.UnitId, out var rows))
        {
            Flow = null;
            return;
        }

        var q = Search?.Trim();
        foreach (var r in rows.Where(r => string.IsNullOrEmpty(q)
            || r.Line.PersonName.Contains(q, StringComparison.CurrentCultureIgnoreCase) || r.Line.PersonnelNumber.Contains(q, StringComparison.CurrentCultureIgnoreCase)
            || r.Serial.Contains(q, StringComparison.CurrentCultureIgnoreCase) || r.Line.ItemName.Contains(q, StringComparison.CurrentCultureIgnoreCase)))
        {
            Transactions.Add(r);
        }

        Flow = DailyFlow.Build(s.Issued, s.StillOut, s.Approved);
    }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var day = DateOnly.FromDateTime(Day ?? DateTime.Today);
        var units = await Api.UnitsAsync(ct);
        var here = Session.CurrentUnit;
        var companies = units.Where(u => u.IsActive && here is not null && u.ParentUnitId == here.Id).OrderBy(u => u.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (companies.Count == 0 && here is not null)
        {
            companies = [here];
        }

        var keep = Selected?.UnitId;
        _byCompany.Clear();
        Companies.Clear();
        foreach (var unit in companies)
        {
            try
            {
                var lines = await Api.DutyIssueLinesAsync(unit.Id, string.Join(',', Statuses), ct);
                var closes = await Api.DutyDayClosesAsync(unit.Id, ct);
                var rows = DailyFlow.ForDay(lines, day);
                _byCompany[unit.Id] = rows;
                var close = closes.FirstOrDefault(c => c.DutyDate == day);
                var issued = rows.Count(r => r.Line.IssuedAt is not null);
                var stillOut = rows.Count(r => DutyIssueStatuses.IsOutStatus(r.Line.StatusCode));
                var sheet = close is not null ? L["DailyActivity.Sheet.Approved"] : rows.Count == 0 ? L["DailyActivity.Sheet.None"] : L["DailyActivity.Sheet.Pending"];
                Companies.Add(new CompanyDayRow(
                    unit.Id, unit.ShortName ?? unit.Name, issued, rows.Count(r => r.Line.StatusCode == "RETURNED"), stillOut, rows.Count(r => DailyFlow.NeedsAttention(r.Line)), sheet, close is not null, close?.ClosedByName));
            }
            catch (ApiException)
            {
                // A company this reader may not see is left out, never shown half-empty.
            }
        }

        Stats.Clear();
        Stats.Add(new(L["DailyActivity.Stat.Approved"], Companies.Count(c => c.Approved), false));
        Stats.Add(new(L["DailyActivity.Stat.Pending"], Companies.Count(c => !c.Approved && c.Issued > 0), true));
        Stats.Add(new(L["DailyIssue.Stat.Issued"], Companies.Sum(c => c.Issued), false));
        Stats.Add(new(L["DailyIssue.Stat.Out"], Companies.Sum(c => c.StillOut), true));
        Selected = (keep is { } id ? Companies.FirstOrDefault(c => c.UnitId == id) : null) ?? Companies.FirstOrDefault(c => c.Issued > 0) ?? Companies.FirstOrDefault();
        return Companies.Count > 0;
    }

    [RelayCommand]
    private async Task PrintSheetAsync()
    {
        if (Selected is not { } s)
        {
            return;
        }

        var day = DateOnly.FromDateTime(Day ?? DateTime.Today);
        string? path = null;
        if (await RunActionAsync(async () => path = await DutyText.DownloadAsync(Api, "daily-sheet", s.UnitId, null, day, day.ToString("yyyyMMdd", CultureInfo.InvariantCulture), CancellationToken.None)))
        {
            Dialogs.OpenFile(path!);
        }
    }
}

/// <summary>Status groupings the daily pages share (mirrors the API's own definition of "out").</summary>
public static class DutyIssueStatuses
{
    public static bool IsOutStatus(string status) => status is "ISSUED" or "HANDED_OVER" or "RETURN_PREPARED";
}
