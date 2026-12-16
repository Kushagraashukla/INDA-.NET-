using System.IO;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

public sealed record PermanentIssueRow(PermanentIssueListItem Item)
{
    public string Stage => Localization.Loc.Instance["IssueStage." + Item.StageCode];

    public string Reason => Item.LastReason ?? string.Empty;

    public string Flags => string.Join(" · ", new[]
    {
        Item.IsUrgent ? Localization.Loc.Instance["Issue.Flag.Urgent"] : null,
        Item.NoDelegateFlag ? Localization.Loc.Instance["Issue.Flag.NoDelegate"] : null,
        Item.IdenticalItemHeld ? Localization.Loc.Instance["Issue.Flag.Duplicate"] : null,
    }.Where(x => x is not null));
}

public sealed record IssueStageRow(IssueStageView Stage)
{
    public string Action => Localization.Loc.Instance["StepAction." + Stage.StepActionCode];

    public string Decision => Stage.DecisionCode is { } d ? Localization.Loc.Instance["Decision." + d] : Localization.Loc.Instance["Decision.PENDING"];

    public string By => Stage.DecidedByName ?? "—";

    public string When => Stage.DecidedAt?.ToLocalTime().ToString("dd MMM yyyy, HHmm' Hrs'", Localization.Loc.Instance.Culture) ?? string.Empty;
}

/// <summary>Shows what the API recorded for one permanent issue, for the HAV portal and the issue desk.</summary>
public static class IssueDetailText
{
    public static string Summarise(PermanentIssueDetail d)
    {
        var l = Localization.Loc.Instance;
        var lines = new List<string>
        {
            $"{d.Item.DemandNumber} — {l["IssueStage." + d.Item.StageCode]}",
            $"{d.Item.PersonName} ({d.Item.PersonnelNumber}) · {d.Item.ItemName}",
            $"{l["Hav.Field.Basis"]}: {d.EntitlementBasis}",
            $"{l["Hav.Entitlement"]}: {l["Entitlement." + d.Entitlement.StatusCode]} ({d.Entitlement.Held}/{(d.Entitlement.Authorised?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "—")})",
        };
        if (!string.IsNullOrWhiteSpace(d.Item.LastReason))
        {
            lines.Add($"{l["Hav.Col.Reason"]}: {d.Item.LastReason}");
        }

        if (d.Order?.OrderNumber is { } order)
        {
            lines.Add($"{l["Hav.Order"]}: {order} ({d.Order.StatusCode})");
        }

        if (d.Reservation is { StateCode: "ACTIVE" or "CONSUMED" } r)
        {
            lines.Add($"{l["Hav.Reserved"]}: {r.SerialNumber}");
        }

        if (d.Handover is { StatusCode: not "CANCELLED" } h)
        {
            lines.Add($"{l["Hav.Voucher"]}: {h.VoucherNumber} ({h.StatusCode})");
            lines.Add($"{l["Hav.Handover.People"]}: {h.PreparedByName ?? "—"} / {h.ArmourerName ?? "—"} / {h.VerifiedByName ?? "—"} / {h.AcknowledgementRecordedByName ?? "—"} / {h.WitnessName ?? "—"} / {h.AccountedByName ?? "—"}");
        }

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>Fetches one of the API's print-ready HTML documents into a temporary file and returns its path.</summary>
    public static async Task<string> DownloadAsync(InventoryApi api, Guid demandId, string kind, string reference, CancellationToken ct)
    {
        var file = await api.PermanentIssueDocumentAsync(demandId, kind, ct);
        var folder = Path.Combine(Path.GetTempPath(), "InventoryPrint");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"{kind}-{reference}.html");
        await File.WriteAllBytesAsync(path, file.Content, ct);
        return path;
    }
}

/// <summary>
/// HAV (Company Havildar) portal: soldiers of the working unit, raising a named-soldier permanent demand (W1 step 1), tracking it, the
/// reason when it is returned, the approval history, and witnessing the handover (step 12). The HAV approves nothing: the API refuses it.
/// </summary>
public sealed partial class HavPortalViewModel(PageContext context) : PageViewModel(context)
{
    private string _attempt = Guid.NewGuid().ToString("N");

    public override string TitleKey => "Nav.HavPortal";

    public override string GroupKey => "Nav.Group.Demands";

    public override string? SubtitleKey => "Hav.Subtitle";

    public IReadOnlyList<ItemTypeListItem> ItemTypes => Reference.ItemTypes.Where(i => i.IsActive && i.TrackingModeCode == "SERIALIZED").OrderBy(i => i.Nomenclature, StringComparer.CurrentCultureIgnoreCase).ToList();

    public ObservableCollection<SoldierListItem> Soldiers { get; } = [];

    public ObservableCollection<PermanentIssueRow> Items { get; } = [];

    public ObservableCollection<IssueStageRow> History { get; } = [];

    public bool CanRaise => Session.Can(Capability.DemandRaise);

    public bool CanWitness => Session.Can(Capability.HandoverWitness) && Selected?.Item is { HandoverStatusCode: "ACKNOWLEDGED", HandoverId: not null };

    public bool CanSubmitSelected => CanRaise && Selected?.Item is { StageCode: "RETURNED-TO-HAV" or "DRAFT" };

    [ObservableProperty]
    public partial HavDashboard? Dashboard { get; set; }

    [ObservableProperty]
    public partial string? Search { get; set; }

    [ObservableProperty]
    public partial SoldierListItem? SelectedSoldier { get; set; }

    [ObservableProperty]
    public partial ItemTypeListItem? SelectedItemType { get; set; }

    [ObservableProperty]
    public partial string? Purpose { get; set; }

    [ObservableProperty]
    public partial string? EntitlementBasis { get; set; }

    [ObservableProperty]
    public partial string? Remarks { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanWitness), nameof(CanSubmitSelected))]
    public partial PermanentIssueRow? Selected { get; set; }

    [ObservableProperty]
    public partial string? Problem { get; set; }

    [ObservableProperty]
    public partial string? DetailSummary { get; set; }

    [ObservableProperty]
    public partial PermanentIssueDetail? Detail { get; set; }

    public bool HasSelection => Selected is not null;

    public bool CanPrintOrder => Detail?.Order?.OrderNumber is not null && Detail.Order.ApprovedAt is not null;

    public bool CanPrintVoucher => Detail?.Handover is { StatusCode: not "CANCELLED" };

    public bool CanPrintChargeSheet => Detail?.Handover?.IssuedAt is not null;

    partial void OnSelectedChanged(PermanentIssueRow? value) => _ = LoadHistoryAsync(value, CancellationToken.None);

    partial void OnDetailChanged(PermanentIssueDetail? value) => OnPropertyChanged(nameof(CanPrintOrder));

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        Dashboard = await Api.HavDashboardAsync(UnitId, ct);
        var items = await Api.PermanentIssuesAsync(UnitId, ct);
        Items.Clear();
        foreach (var item in items)
        {
            Items.Add(new PermanentIssueRow(item));
        }

        await SearchSoldiersAsync(ct);
        return true;
    }

    [RelayCommand]
    private async Task SearchSoldiersAsync(CancellationToken ct)
    {
        var soldiers = await Api.PermanentIssueSoldiersAsync(UnitId, Search, ct);
        Soldiers.Clear();
        foreach (var s in soldiers)
        {
            Soldiers.Add(s);
        }
    }

    private async Task LoadHistoryAsync(PermanentIssueRow? row, CancellationToken ct)
    {
        History.Clear();
        Detail = null;
        DetailSummary = null;
        OnPropertyChanged(nameof(HasSelection));
        if (row is null)
        {
            return;
        }

        try
        {
            var detail = await Api.PermanentIssueAsync(row.Item.DemandId, ct);
            Detail = detail;
            DetailSummary = IssueDetailText.Summarise(detail);
            OnPropertyChanged(nameof(CanPrintVoucher));
            OnPropertyChanged(nameof(CanPrintChargeSheet));
            foreach (var stage in detail.Stages)
            {
                History.Add(new IssueStageRow(stage));
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Problem = ex.Message;
        }
    }

    /// <summary>Step 1: creates the demand for the selected soldier and sends it into the chain; the DEM number comes from the API.</summary>
    [RelayCommand]
    private async Task RaiseAsync(CancellationToken ct)
    {
        Problem = null;
        if (SelectedSoldier is null || SelectedItemType is null || string.IsNullOrWhiteSpace(Purpose) || string.IsNullOrWhiteSpace(EntitlementBasis))
        {
            Problem = L["Hav.Problem.Missing"];
            return;
        }

        PermanentIssueCreated? created = null;
        if (await RunActionAsync(async () =>
            {
                created = await Api.CreatePermanentIssueAsync(
                    new CreatePermanentIssue(UnitId, SelectedSoldier.PersonId, SelectedItemType.Id, Purpose.Trim(), EntitlementBasis.Trim(), null, string.IsNullOrWhiteSpace(Remarks) ? null : Remarks.Trim()), ct, _attempt);
                await Api.SubmitPermanentIssueAsync(created.DemandId, ct, _attempt + "-submit");
            }))
        {
            Announce(UserMessage.Success(L.Format("Hav.Raised", created!.DemandNumber), created.IdenticalItemHeld ? L["Hav.Raised.Duplicate"] : L["Hav.Raised.Detail"]), L.Format("Hav.Raised", created.DemandNumber), created.DemandNumber);
            _attempt = Guid.NewGuid().ToString("N");
            Purpose = EntitlementBasis = Remarks = null;
            await LoadSafelyAsync(ct);
        }
    }

    /// <summary>Opens one of the API's printable documents (demand-form, issue-order, issue-voucher, charge-sheet) for the selected demand.</summary>
    [RelayCommand]
    private async Task PrintAsync(string? kind)
    {
        if (Selected is not { } row || kind is null)
        {
            return;
        }

        string? path = null;
        if (await RunActionAsync(async () => path = await IssueDetailText.DownloadAsync(Api, row.Item.DemandId, kind, row.Item.DemandNumber, CancellationToken.None)))
        {
            Dialogs.OpenFile(path!);
        }
    }

    /// <summary>Resends a demand that came back to the HAV, after the reason has been read and corrected with the approver.</summary>
    [RelayCommand]
    private async Task ResubmitAsync(CancellationToken ct)
    {
        if (Selected is { } row && await RunActionAsync(() => Api.SubmitPermanentIssueAsync(row.Item.DemandId, ct, Guid.NewGuid().ToString("N"))))
        {
            await LoadSafelyAsync(ct);
        }
    }

    /// <summary>Step 12: the HAV witnesses the handover after the soldier has acknowledged at the counter.</summary>
    [RelayCommand]
    private async Task WitnessAsync(CancellationToken ct)
    {
        if (Selected?.Item.HandoverId is { } handoverId && await RunActionAsync(() => Api.HandoverStepAsync(handoverId, "witness", Remarks, ct)))
        {
            Announce(UserMessage.Success(L["Hav.Witnessed"], L["Hav.Witnessed.Detail"]), L["Hav.Witnessed"], Selected.Item.DemandNumber);
            await LoadSafelyAsync(ct);
        }
    }
}

public sealed record IssueDeskRow(IssueDeskItem Entry)
{
    public PermanentIssueListItem Item => Entry.Item;

    public string Action => Localization.Loc.Instance["IssueAction." + Entry.ActionCode];

    public string Stage => Localization.Loc.Instance["IssueStage." + Entry.Item.StageCode];
}

/// <summary>
/// What waits for the signed-in role in the permanent-issue chain: reserve a serial, prepare the voucher, confirm serviceability, verify,
/// record the soldier's acknowledgement, witness, account. Approval-chain decisions are taken on the Approvals page. Each button calls the
/// API step, which re-checks role, stage and the maker-checker separation.
/// </summary>
public sealed partial class IssueDeskViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.IssueDesk";

    public override string GroupKey => "Nav.Group.Demands";

    public override string? SubtitleKey => "Desk.Subtitle";

    public ObservableCollection<IssueDeskRow> Rows { get; } = [];

    public ObservableCollection<PermanentIssueListItem> NoDelegate { get; } = [];

    public ObservableCollection<ReservableSerial> Serials { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NeedsSerial), nameof(NeedsDefect))]
    public partial IssueDeskRow? Selected { get; set; }

    [ObservableProperty]
    public partial ReservableSerial? SelectedSerial { get; set; }

    [ObservableProperty]
    public partial string? Remarks { get; set; }

    [ObservableProperty]
    public partial string? Defect { get; set; }

    [ObservableProperty]
    public partial string? DetailSummary { get; set; }

    [ObservableProperty]
    public partial PermanentIssueDetail? Detail { get; set; }

    public bool HasSelection => Selected is not null;

    [RelayCommand]
    private async Task PrintAsync(string? kind)
    {
        if (Selected is not { } row || kind is null)
        {
            return;
        }

        string? path = null;
        if (await RunActionAsync(async () => path = await IssueDetailText.DownloadAsync(Api, row.Item.DemandId, kind, row.Item.DemandNumber, CancellationToken.None)))
        {
            Dialogs.OpenFile(path!);
        }
    }

    public bool NeedsSerial => Selected?.Entry.ActionCode == "RESERVE";

    public bool NeedsDefect => Selected?.Entry.ActionCode == "CONFIRM_SERVICEABILITY";

    partial void OnSelectedChanged(IssueDeskRow? value)
    {
        OnPropertyChanged(nameof(HasSelection));
        _ = LoadSerialsAsync(value, CancellationToken.None);
    }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var desk = await Api.IssueDeskAsync(UnitId, ct);
        Rows.Clear();
        foreach (var item in desk.Items)
        {
            Rows.Add(new IssueDeskRow(item));
        }

        NoDelegate.Clear();
        foreach (var item in desk.NoDelegateFlagged)
        {
            NoDelegate.Add(item);
        }

        return Rows.Count > 0 || NoDelegate.Count > 0;
    }

    private async Task LoadSerialsAsync(IssueDeskRow? row, CancellationToken ct)
    {
        Serials.Clear();
        Detail = null;
        DetailSummary = null;
        if (row is null)
        {
            return;
        }

        try
        {
            Detail = await Api.PermanentIssueAsync(row.Item.DemandId, ct);
            DetailSummary = IssueDetailText.Summarise(Detail);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            DetailSummary = ex.Message;
        }

        if (row.Entry.ActionCode != "RESERVE")
        {
            return;
        }

        foreach (var s in await Api.ReservableSerialsAsync(row.Item.DemandId, ct))
        {
            Serials.Add(s);
        }
    }

    [RelayCommand]
    private async Task PerformAsync(CancellationToken ct)
    {
        if (Selected is not { } row)
        {
            return;
        }

        var item = row.Item;
        if (row.Entry.ActionCode == "DECIDE")
        {
            await NavigateAsync(PageKey.Approvals);
            return;
        }

        Func<Task>? call = row.Entry.ActionCode switch
        {
            "RESERVE" when SelectedSerial is { } serial => () => Api.ReserveSerialAsync(item.DemandId, serial.SerializedItemId, ct),
            "PREPARE_VOUCHER" => () => Api.PrepareVoucherAsync(item.DemandId, ct),
            "CONFIRM_SERVICEABILITY" when item.HandoverId is { } h => () => Api.ConfirmServiceabilityAsync(h, new ServiceabilityRequest(string.IsNullOrWhiteSpace(Defect), Remarks, string.IsNullOrWhiteSpace(Defect) ? null : Defect.Trim()), ct),
            "VERIFY" when item.HandoverId is { } h => () => Api.HandoverStepAsync(h, "verify", Remarks, ct),
            "ACKNOWLEDGE" when item.HandoverId is { } h => () => Api.HandoverStepAsync(h, "acknowledge", Remarks, ct),
            "WITNESS" when item.HandoverId is { } h => () => Api.HandoverStepAsync(h, "witness", Remarks, ct),
            "ACCOUNT" when item.HandoverId is { } h => () => Api.HandoverStepAsync(h, "account", Remarks, ct),
            "MARK_URGENT" => () => Api.MarkUrgentAsync(item.DemandId, Remarks, ct),
            _ => null,
        };
        if (call is not null && await RunActionAsync(call))
        {
            Announce(UserMessage.Success(row.Action, item.DemandNumber), row.Action, item.DemandNumber);
            Remarks = Defect = null;
            await LoadSafelyAsync(ct);
        }
    }
}

/// <summary>
/// Ammunition Custodian portal: ammunition stock by lot, its receipt and issue records, work still pending and the standing reports.
/// Administrative accounting only. It has no approval authority and is separate from the HAV portal.
/// </summary>
public sealed partial class AmmunitionPortalViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.AmmunitionPortal";

    public override string GroupKey => "Nav.Group.Demands";

    public override string? SubtitleKey => "Ammo.Subtitle";

    public ObservableCollection<AmmunitionStockLine> Stock { get; } = [];

    public ObservableCollection<AmmunitionDocumentLine> Documents { get; } = [];

    public ObservableCollection<AmmunitionPending> Pending { get; } = [];

    public ObservableCollection<string> ReportCodes { get; } = [];

    public bool CanOpenReports => Session.Can(Capability.Reports);

    [ObservableProperty]
    public partial string? Summary { get; set; }

    [RelayCommand]
    private Task OpenReportsAsync() => NavigateAsync(PageKey.Reports);

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var portal = await Api.AmmunitionPortalAsync(UnitId, ct);
        Fill(ReportCodes, portal.ReportCodes);
        Summary = L.Format("Ammo.Summary", portal.Stock.Count, portal.Stock.Sum(x => x.Quantity), portal.Pending.Count);
        Fill(Stock, portal.Stock);
        Fill(Documents, portal.Documents);
        Fill(Pending, portal.Pending);
        return true;
    }

    private static void Fill<T>(ObservableCollection<T> target, IEnumerable<T> source)
    {
        target.Clear();
        foreach (var x in source)
        {
            target.Add(x);
        }
    }
}

/// <summary>
/// The Adjutant's leave roster: who is absent, who covers, for what period. Candidates come from the API (users who may decide approvals in
/// the unit); the API validates the period and that a delegate may decide, and refuses anyone without the roster permission.
/// </summary>
public sealed partial class LeaveRosterViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.LeaveRoster";

    public override string GroupKey => "Nav.Group.Demands";

    public override string? SubtitleKey => "Roster.Subtitle";

    public ObservableCollection<DelegationListItem> Entries { get; } = [];

    public ObservableCollection<ApproverCandidate> Candidates { get; } = [];

    public ObservableCollection<PermanentIssueListItem> Flagged { get; } = [];

    [ObservableProperty]
    public partial ApproverCandidate? Absent { get; set; }

    [ObservableProperty]
    public partial ApproverCandidate? Cover { get; set; }

    [ObservableProperty]
    public partial DateTime? FromDate { get; set; } = DateTime.Today;

    [ObservableProperty]
    public partial DateTime? ToDate { get; set; } = DateTime.Today.AddDays(7);

    [ObservableProperty]
    public partial string? Remarks { get; set; }

    [ObservableProperty]
    public partial DelegationListItem? SelectedEntry { get; set; }

    [ObservableProperty]
    public partial string? Problem { get; set; }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var entries = await Api.DelegationsAsync(UnitId, ct);
        Entries.Clear();
        foreach (var e in entries)
        {
            Entries.Add(e);
        }

        Candidates.Clear();
        foreach (var c in await Api.RosterCandidatesAsync(UnitId, ct))
        {
            Candidates.Add(c);
        }

        Flagged.Clear();
        foreach (var f in (await Api.IssueDeskAsync(UnitId, ct)).NoDelegateFlagged)
        {
            Flagged.Add(f);
        }

        return true;
    }

    [RelayCommand]
    private async Task AddAsync(CancellationToken ct)
    {
        Problem = null;
        if (Absent is null || FromDate is null || ToDate is null)
        {
            Problem = L["Roster.Problem.Missing"];
            return;
        }

        if (ToDate < FromDate)
        {
            Problem = L["Roster.Problem.Period"];
            return;
        }

        if (await RunActionAsync(() => Api.CreateDelegationAsync(
                new CreateDelegation(Absent.UserId, Cover?.UserId, UnitId, DateOnly.FromDateTime(FromDate.Value), DateOnly.FromDateTime(ToDate.Value), string.IsNullOrWhiteSpace(Remarks) ? null : Remarks.Trim()), ct)))
        {
            Announce(UserMessage.Success(L["Roster.Added"], Absent.DisplayName), L["Roster.Added"], Absent.DisplayName);
            Absent = null;
            Cover = null;
            Remarks = null;
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task CancelEntryAsync(CancellationToken ct)
    {
        if (SelectedEntry is { CancelledAt: null } entry && await RunActionAsync(() => Api.CancelDelegationAsync(entry.Id, ct)))
        {
            Announce(UserMessage.Success(L["Roster.Cancelled"], entry.AbsentName), L["Roster.Cancelled"], entry.AbsentName);
            await LoadSafelyAsync(ct);
        }
    }
}
