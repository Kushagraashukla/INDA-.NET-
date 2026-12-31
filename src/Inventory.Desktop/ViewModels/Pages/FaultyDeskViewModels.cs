using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Localization;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

/// <summary>An item with an open defect that nobody has taken in yet.</summary>
public sealed partial class FaultReportedRow(FaultReportedItem item) : ObservableObject
{
    public FaultReportedItem Item { get; } = item;

    /// <summary>Ticked so several items can be taken in together.</summary>
    [ObservableProperty]
    public partial bool Marked { get; set; }

    public string ItemName => Item.ItemName;

    public string Serial => Item.SerialNumber;

    public string Defects => string.Join(", ", Item.DefectNumbers);

    public string Description => Item.Description;

    public string Where => Loc.Instance[Item.IsIssued ? "FaultyDesk.Where.Issued" : "FaultyDesk.Where.Store"];

    public string ReportedText => Item.ReportedAt.ToLocalTime().ToString("dd MMM yyyy", Loc.Instance.Culture);
}

/// <summary>A case in the repair tracker.</summary>
public sealed partial class FaultyFlowRow(FaultyOpenFlow flow) : ObservableObject
{
    public FaultyOpenFlow Flow { get; } = flow;

    /// <summary>Ticked so one step can be done for several cases together.</summary>
    [ObservableProperty]
    public partial bool Marked { get; set; }

    public string ItemName => Flow.ItemName;

    public string Serial => Flow.SerialNumber;

    public string Stage => Loc.Instance["FaultyStage." + Flow.StageCode];

    public string Demand => Flow.DemandNumber ?? "—";

    public int Days => Flow.AgeDays;

    public string Alert => Flow.Escalated ? Loc.Instance["FaultyDesk.Alert.Escalated"] : Flow.Aged ? Loc.Instance["FaultyDesk.Alert.Aged"] : string.Empty;
}

public sealed record FaultyHistoryRow(FaultyHistoryLine Line)
{
    public string When => Line.At.ToLocalTime().ToString("dd MMM yyyy, HHmm", Loc.Instance.Culture);

    public string Stage => Loc.Instance["FaultyStage." + Line.ToStage];

    public string By => Line.ByName ?? "—";

    public string Note => Line.Note ?? string.Empty;
}

public sealed record ClassificationChoice(string Code, string Text);

/// <summary>
/// W4 faulty item on one desk: take in, classify, review, repair demand, CO decision, dispatch, tracking, technical acceptance, record confirmation.
/// Each button is shown only to the role that does that step and only at the stage it belongs to; the API enforces the same. The item itself travels
/// on an ordinary Transfer (W6) to the workshop and back; a defect found on an issued item first comes back through Return / take back an item (W3).
/// </summary>
public sealed partial class FaultyDeskViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.FaultyDesk";

    public override string GroupKey => "Nav.Group.Stock";

    public override string? SubtitleKey => "FaultyDesk.Subtitle";

    public ObservableCollection<FaultReportedRow> Reported { get; } = [];

    public ObservableCollection<FaultyFlowRow> Cases { get; } = [];

    public ObservableCollection<FaultyHistoryRow> History { get; } = [];

    public IReadOnlyList<ClassificationChoice> Classifications { get; } =
    [
        .. new[] { "SERVICEABLE", "REPAIRABLE_IN_UNIT", "NEEDS_HIGHER_WORKSHOP", "UNSERVICEABLE" }.Select(c => new ClassificationChoice(c, Loc.Instance[$"FaultyDesk.Class.{c}"])),
    ];

    public IReadOnlyList<string> ReasonChoices => [.. Enumerable.Range(1, 3).Select(i => L[$"FaultyDesk.ReasonChoice.{i}"])];

    // ---- who may do what (the backend enforces the same) ---------------------------------------------------------

    public bool HasDetail => Detail is not null;

    private string Stage => Detail is { IsClosed: false } d ? d.StageCode : string.Empty;

    public bool ShowTakeIn => SelectedReported is { Item.IsIssued: false } && Session.Can(Capability.RepairTakeIn);

    public bool ShowIssuedHint => SelectedReported is { Item.IsIssued: true };

    public bool ShowAssess => Stage == "UNDER_ASSESSMENT" && Session.Can(Capability.MaintenanceCertify);

    public bool ShowReview => Stage == "ASSESSED" && Session.Can(Capability.RepairReview);

    public bool ShowDemand => Stage == "REVIEWED" && Session.Can(Capability.RepairDemand);

    public bool ShowDecide => Stage == "DEMAND_RAISED" && Session.Can(Capability.RepairApprove);

    public bool ShowDispatched => Stage == "DEMAND_APPROVED" && Session.Can(Capability.RepairTakeIn);

    public bool ShowReturned => Stage == "AT_WORKSHOP" && Session.Can(Capability.RepairTakeIn);

    public bool ShowAccept => Stage is "RETURNED" or "IN_UNIT_REPAIR" && Session.Can(Capability.MaintenanceCertify);

    public bool ShowConfirm => Stage == "ACCEPTED"
        && ((Session.Can(Capability.RepairReview) && Detail is { JcoConfirmed: false }) || (Session.Can(Capability.RepairDemand) && Detail is { QmConfirmed: false }));

    public bool HasReasonStep => ShowDecide || ShowAccept;

    public bool NoStepForYou => HasDetail && Stage.Length > 0
        && !(ShowAssess || ShowReview || ShowDemand || ShowDecide || ShowDispatched || ShowReturned || ShowAccept || ShowConfirm);

    public bool CanPrint => Detail is not null;

    public bool CanPrintDemand => Detail?.DemandNumber is not null;

    // ---- selection and fields ----------------------------------------------------------------------------------------

    [ObservableProperty]
    public partial FaultReportedRow? SelectedReported { get; set; }

    [ObservableProperty]
    public partial FaultyFlowRow? SelectedCase { get; set; }

    [ObservableProperty]
    public partial FaultyFlowDetail? Detail { get; set; }

    [ObservableProperty]
    public partial string? DetailText { get; set; }

    [ObservableProperty]
    public partial string? Problem { get; set; }

    [ObservableProperty]
    public partial ClassificationChoice? Classification { get; set; }

    [ObservableProperty]
    public partial string? Findings { get; set; }

    [ObservableProperty]
    public partial bool Negligence { get; set; }

    [ObservableProperty]
    public partial string? Remarks { get; set; }

    [ObservableProperty]
    public partial string? Authority { get; set; }

    [ObservableProperty]
    public partial string? Reason { get; set; }

    private Guid? _focusId;

    /// <summary>Opened from "Your pending work" with the record id: that record is opened and ticked, together with the others waiting at the same stage.</summary>
    public override Task OnNavigatedToAsync(object? parameter, CancellationToken ct)
    {
        _focusId = parameter as Guid?;
        return base.OnNavigatedToAsync(parameter, ct);
    }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var selected = _focusId ?? SelectedCase?.Flow.FlowId;
        Reported.Clear();
        foreach (var row in (await Api.FaultyReportedAsync(UnitId, ct)).Select(r => new FaultReportedRow(r)))
        {
            row.PropertyChanged += OnRowMarked;
            Reported.Add(row);
        }

        Cases.Clear();
        foreach (var row in (await Api.FaultyOpenAsync(UnitId, ct)).Select(r => new FaultyFlowRow(r)))
        {
            row.PropertyChanged += OnRowMarked;
            Cases.Add(row);
        }

        SelectedReported = null;
        SelectedCase = selected is { } id ? Cases.FirstOrDefault(c => c.Flow.FlowId == id) : null;
        if (_focusId is { } focus)
        {
            _focusId = null;
            if (SelectedCase is { } target)
            {
                foreach (var same in Cases.Where(c => c.Flow.StageCode == target.Flow.StageCode))
                {
                    same.Marked = true;
                }
            }
            else if (Reported.FirstOrDefault(r => r.Item.SerializedItemId == focus) is { } reported)
            {
                SelectedReported = reported;
                foreach (var same in Reported.Where(r => !r.Item.IsIssued))
                {
                    same.Marked = true;
                }
            }
        }

        if (SelectedCase is null && SelectedReported is null)
        {
            ShowDetail(null);
        }

        return true;
    }

    partial void OnSelectedCaseChanged(FaultyFlowRow? value)
    {
        if (value is not null)
        {
            SelectedReported = null;
        }

        _ = LoadDetailAsync(value);
    }

    partial void OnSelectedReportedChanged(FaultReportedRow? value)
    {
        if (value is not null && SelectedCase is not null)
        {
            SelectedCase = null;
        }

        OnPropertyChanged(nameof(ShowTakeIn));
        OnPropertyChanged(nameof(ShowIssuedHint));
    }

    private async Task LoadDetailAsync(FaultyFlowRow? row)
    {
        Problem = null;
        if (row is null)
        {
            ShowDetail(null);
            return;
        }

        FaultyFlowDetail? detail = null;
        if (await RunActionAsync(async () => detail = await Api.FaultyFlowAsync(row.Flow.FlowId, CancellationToken.None)))
        {
            ShowDetail(detail);
        }
    }

    private void ShowDetail(FaultyFlowDetail? detail)
    {
        Detail = detail;
        History.Clear();
        foreach (var h in detail?.History ?? [])
        {
            History.Add(new FaultyHistoryRow(h));
        }

        DetailText = detail is null ? null : Describe(detail);
        OnPropertyChanged(string.Empty); // every "may this role do this now" flag follows the stage
    }

    private static string Describe(FaultyFlowDetail d)
    {
        var t = Loc.Instance;
        var parts = new List<string>
        {
            t.Format("FaultyDesk.Detail.Head", d.ItemName, d.SerialNumber, d.CaseNumber ?? "—"),
            t.Format("FaultyDesk.Detail.Stage", t["FaultyStage." + d.StageCode]),
            t.Format("FaultyDesk.Detail.Defects", string.Join(", ", d.DefectNumbers), string.Join("; ", d.DefectDescriptions)),
        };
        if (d.Classification is not null)
        {
            parts.Add(t.Format("FaultyDesk.Detail.Classification", t[$"FaultyDesk.Class.{d.Classification}"], d.Findings ?? "—"));
        }

        if (d.DemandNumber is not null)
        {
            parts.Add(t.Format("FaultyDesk.Detail.Demand", d.DemandNumber, d.AuthorityReference ?? "—", d.DemandStatus ?? "—"));
        }

        if (d.OutwardDispatchNumber is not null)
        {
            parts.Add(t.Format("FaultyDesk.Detail.Dispatch", d.OutwardDispatchNumber, d.Round));
        }

        if (d.StageCode == "ACCEPTED")
        {
            parts.Add(t.Format("FaultyDesk.Detail.Confirmed", t[d.JcoConfirmed ? "FaultyDesk.Yes" : "FaultyDesk.No"], t[d.QmConfirmed ? "FaultyDesk.Yes" : "FaultyDesk.No"]));
        }

        return string.Join("  ·  ", parts);
    }

    private async Task AfterActionAsync(string messageKey, object? arg, CancellationToken ct)
    {
        var flow = SelectedCase?.Flow.FlowId;
        Announce(UserMessage.Success(L.Format(messageKey, arg), L[messageKey + ".Detail"]), L.Format(messageKey, arg), Detail?.CaseNumber);
        Problem = null;
        await LoadSafelyAsync(ct);
        SelectedCase = flow is { } id ? Cases.FirstOrDefault(c => c.Flow.FlowId == id) : null;
    }

    // ---- step 2: the Kote NCO takes the item in and tags it -----------------------------------------------------------

    [RelayCommand]
    private async Task TakeInAsync(CancellationToken ct)
    {
        Problem = null;
        if (SelectedReported is not { } r)
        {
            return;
        }

        FaultyStepResult? result = null;
        if (await RunActionAsync(async () => result = await Api.FaultyTakeInAsync(r.Item.SerializedItemId, ct)))
        {
            Announce(UserMessage.Success(L.Format("FaultyDesk.TakenIn", r.Serial), L["FaultyDesk.TakenIn.Detail"]), L.Format("FaultyDesk.TakenIn", r.Serial), result!.Reference);
            await LoadSafelyAsync(ct);
            SelectedCase = Cases.FirstOrDefault(c => c.Flow.FlowId == result.FlowId);
        }
    }

    // ---- step 3: the Armourer classifies -------------------------------------------------------------------------------

    [RelayCommand]
    private async Task AssessAsync(CancellationToken ct)
    {
        Problem = null;
        if (Detail is not { } d)
        {
            return;
        }

        if (Classification is null)
        {
            Problem = L["FaultyDesk.Problem.Classification"];
            return;
        }

        if (await RunActionAsync(() => Api.FaultyAssessAsync(d.FlowId, new FaultyAssessBody(Classification.Code, Findings?.Trim(), Negligence), ct)))
        {
            Classification = null;
            Findings = null;
            Negligence = false;
            await AfterActionAsync("FaultyDesk.Assessed", d.SerialNumber, ct);
        }
    }

    // ---- step 4: the Kote JCO reviews ----------------------------------------------------------------------------------

    [RelayCommand]
    private async Task ReviewAsync(CancellationToken ct)
    {
        if (Detail is { } d && await RunActionAsync(() => Api.FaultyReviewAsync(d.FlowId, Remarks?.Trim(), ct)))
        {
            Remarks = null;
            await AfterActionAsync("FaultyDesk.Reviewed", d.SerialNumber, ct);
        }
    }

    // ---- steps 5 and 6: demand and the CO's decision --------------------------------------------------------------------

    [RelayCommand]
    private async Task RaiseDemandAsync(CancellationToken ct)
    {
        Problem = null;
        if (Detail is not { } d)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(Authority))
        {
            Problem = L["FaultyDesk.Problem.Authority"];
            return;
        }

        FaultyStepResult? result = null;
        if (await RunActionAsync(async () => result = await Api.FaultyDemandAsync(d.FlowId, Authority.Trim(), ct)))
        {
            Authority = null;
            await AfterActionAsync("FaultyDesk.Demanded", result!.Reference, ct);
        }
    }

    [RelayCommand]
    private async Task ApproveAsync(CancellationToken ct)
    {
        if (Detail is { } d && await RunActionAsync(() => Api.FaultyDecideAsync(d.FlowId, true, null, ct)))
        {
            await AfterActionAsync("FaultyDesk.Approved", d.DemandNumber, ct);
        }
    }

    [RelayCommand]
    private async Task RejectAsync(CancellationToken ct)
    {
        Problem = null;
        if (Detail is not { } d)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(Reason))
        {
            Problem = L["FaultyDesk.Problem.Reason"];
            return;
        }

        if (await RunActionAsync(() => Api.FaultyDecideAsync(d.FlowId, false, Reason.Trim(), ct)))
        {
            Reason = null;
            await AfterActionAsync("FaultyDesk.Rejected", d.DemandNumber, ct);
        }
    }

    // ---- step 7: dispatch and return (the item itself travels on a W6 transfer) ----------------------------------------------

    [RelayCommand]
    private async Task DispatchedAsync(CancellationToken ct)
    {
        FaultyStepResult? result = null;
        if (Detail is { } d && await RunActionAsync(async () => result = await Api.FaultyDispatchedAsync(d.FlowId, ct)))
        {
            await AfterActionAsync("FaultyDesk.Dispatched", result!.Reference, ct);
        }
    }

    [RelayCommand]
    private async Task ReturnedAsync(CancellationToken ct)
    {
        if (Detail is { } d && await RunActionAsync(() => Api.FaultyReturnedAsync(d.FlowId, ct)))
        {
            await AfterActionAsync("FaultyDesk.Returned", d.SerialNumber, ct);
        }
    }

    // ---- step 9: technical acceptance ----------------------------------------------------------------------------------

    [RelayCommand]
    private async Task AcceptAsync(CancellationToken ct)
    {
        if (Detail is { } d && await RunActionAsync(() => Api.FaultyAcceptAsync(d.FlowId, true, Findings?.Trim(), ct)))
        {
            Findings = null;
            await AfterActionAsync("FaultyDesk.Accepted", d.SerialNumber, ct);
        }
    }

    [RelayCommand]
    private async Task NotAcceptAsync(CancellationToken ct)
    {
        Problem = null;
        if (Detail is not { } d)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(Reason))
        {
            Problem = L["FaultyDesk.Problem.NotAccepted"];
            return;
        }

        if (await RunActionAsync(() => Api.FaultyAcceptAsync(d.FlowId, false, Reason.Trim(), ct)))
        {
            Reason = null;
            await AfterActionAsync("FaultyDesk.NotAccepted", d.SerialNumber, ct);
        }
    }

    // ---- step 10: each owner confirms their own record ------------------------------------------------------------------------

    [RelayCommand]
    private async Task ConfirmAsync(CancellationToken ct)
    {
        if (Detail is { } d && await RunActionAsync(() => Api.FaultyConfirmAsync(d.FlowId, ct)))
        {
            await AfterActionAsync("FaultyDesk.Confirmed", d.SerialNumber, ct);
        }
    }

    // ---- several cases at once ----------------------------------------------------------------------------------------

    private void OnRowMarked(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FaultyFlowRow.Marked))
        {
            OnPropertyChanged(string.Empty);
        }
    }

    private IEnumerable<FaultyFlowRow> MarkedAt(string stage) => Cases.Where(c => c.Marked && c.Flow.StageCode == stage);

    public bool ShowBulkTakeIn => Session.Can(Capability.RepairTakeIn) && Reported.Count(r => r.Marked && !r.Item.IsIssued) > 1;

    public bool ShowBulkAssess => Session.Can(Capability.MaintenanceCertify) && MarkedAt("UNDER_ASSESSMENT").Count() > 1;

    public bool ShowBulkReview => Session.Can(Capability.RepairReview) && MarkedAt("ASSESSED").Count() > 1;

    public bool ShowBulkDemand => Session.Can(Capability.RepairDemand) && MarkedAt("REVIEWED").Count() > 1;

    public bool ShowBulkApprove => Session.Can(Capability.RepairApprove) && MarkedAt("DEMAND_RAISED").Count() > 1;

    public bool ShowBulkDispatched => Session.Can(Capability.RepairTakeIn) && MarkedAt("DEMAND_APPROVED").Count() > 1;

    public bool ShowBulkReturned => Session.Can(Capability.RepairTakeIn) && MarkedAt("AT_WORKSHOP").Count() > 1;

    public bool ShowBulkAccept => Session.Can(Capability.MaintenanceCertify) && MarkedAt("RETURNED").Concat(MarkedAt("IN_UNIT_REPAIR")).Count() > 1;

    public bool ShowBulkConfirm => Cases.Count(c => c.Marked && c.Flow.StageCode == "ACCEPTED"
        && ((Session.Can(Capability.RepairReview) && !c.Flow.JcoConfirmed) || (Session.Can(Capability.RepairDemand) && !c.Flow.QmConfirmed))) > 1;

    public bool HasBulk => ShowBulkTakeIn || ShowBulkAssess || ShowBulkReview || ShowBulkDemand || ShowBulkApprove
        || ShowBulkDispatched || ShowBulkReturned || ShowBulkAccept || ShowBulkConfirm;

    [RelayCommand]
    private async Task BulkTakeInAsync(CancellationToken ct)
    {
        var rows = Reported.Where(r => r.Marked && !r.Item.IsIssued).ToList();
        await BulkAsync(rows.Select(r => (r.Serial, (Func<Task>)(() => Api.FaultyTakeInAsync(r.Item.SerializedItemId, ct)))), ct);
    }

    [RelayCommand]
    private async Task BulkAssessAsync(CancellationToken ct)
    {
        Problem = null;
        if (Classification is null)
        {
            Problem = L["FaultyDesk.Problem.Classification"];
            return;
        }

        var body = new FaultyAssessBody(Classification.Code, Findings?.Trim(), Negligence);
        await BulkAsync(MarkedAt("UNDER_ASSESSMENT").Select(c => (c.Serial, (Func<Task>)(() => Api.FaultyAssessAsync(c.Flow.FlowId, body, ct)))), ct);
    }

    [RelayCommand]
    private Task BulkReviewAsync(CancellationToken ct) =>
        BulkAsync(MarkedAt("ASSESSED").Select(c => (c.Serial, (Func<Task>)(() => Api.FaultyReviewAsync(c.Flow.FlowId, Remarks?.Trim(), ct)))), ct);

    [RelayCommand]
    private async Task BulkDemandAsync(CancellationToken ct)
    {
        Problem = null;
        if (string.IsNullOrWhiteSpace(Authority))
        {
            Problem = L["FaultyDesk.Problem.Authority"];
            return;
        }

        await BulkAsync(MarkedAt("REVIEWED").Select(c => (c.Serial, (Func<Task>)(() => Api.FaultyDemandAsync(c.Flow.FlowId, Authority.Trim(), ct)))), ct);
    }

    [RelayCommand]
    private Task BulkApproveAsync(CancellationToken ct) =>
        BulkAsync(MarkedAt("DEMAND_RAISED").Select(c => (c.Serial, (Func<Task>)(() => Api.FaultyDecideAsync(c.Flow.FlowId, true, null, ct)))), ct);

    [RelayCommand]
    private Task BulkDispatchedAsync(CancellationToken ct) =>
        BulkAsync(MarkedAt("DEMAND_APPROVED").Select(c => (c.Serial, (Func<Task>)(() => Api.FaultyDispatchedAsync(c.Flow.FlowId, ct)))), ct);

    [RelayCommand]
    private Task BulkReturnedAsync(CancellationToken ct) =>
        BulkAsync(MarkedAt("AT_WORKSHOP").Select(c => (c.Serial, (Func<Task>)(() => Api.FaultyReturnedAsync(c.Flow.FlowId, ct)))), ct);

    [RelayCommand]
    private Task BulkAcceptAsync(CancellationToken ct) =>
        BulkAsync(MarkedAt("RETURNED").Concat(MarkedAt("IN_UNIT_REPAIR")).Select(c => (c.Serial, (Func<Task>)(() => Api.FaultyAcceptAsync(c.Flow.FlowId, true, Findings?.Trim(), ct)))), ct);

    [RelayCommand]
    private Task BulkConfirmAsync(CancellationToken ct) =>
        BulkAsync(Cases.Where(c => c.Marked && c.Flow.StageCode == "ACCEPTED").Select(c => (c.Serial, (Func<Task>)(() => Api.FaultyConfirmAsync(c.Flow.FlowId, ct)))), ct);

    /// <summary>Does the same step for every ticked case. A case that is refused is named and the rest go on.</summary>
    private async Task BulkAsync(IEnumerable<(string Serial, Func<Task> Step)> work, CancellationToken ct)
    {
        Problem = null;
        var done = new List<string>();
        var refused = new List<string>();
        foreach (var (serial, step) in work.ToList())
        {
            if (await RunActionAsync(step))
            {
                done.Add(serial);
            }
            else
            {
                refused.Add(serial);
            }
        }

        await LoadSafelyAsync(ct);
        if (refused.Count > 0)
        {
            Problem = L.Format("FaultyDesk.Bulk.Refused", string.Join(", ", refused));
        }

        if (done.Count > 0)
        {
            Announce(UserMessage.Success(L.Format("FaultyDesk.Bulk.Done", done.Count), string.Join(", ", done)), L.Format("FaultyDesk.Bulk.Done", done.Count), null);
        }
    }

    // ---- prints --------------------------------------------------------------------------------------------------------

    [RelayCommand]
    private Task PrintDefectAsync() => PrintAsync("defect-report", Detail?.FlowId, Detail?.SerialNumber);

    [RelayCommand]
    private Task PrintDemandAsync() => PrintAsync("repair-demand", Detail?.FlowId, Detail?.DemandNumber);

    [RelayCommand]
    private Task PrintRecordAsync() => PrintAsync("technical-inspection-record", Detail?.FlowId, Detail?.SerialNumber);

    [RelayCommand]
    private Task PrintPendingAsync() => PrintAsync("pending-repair-list", UnitId, "pending");

    private async Task PrintAsync(string kind, Guid? id, string? reference)
    {
        if (id is not { } target)
        {
            return;
        }

        string? path = null;
        if (await RunActionAsync(async () =>
        {
            var file = await Api.FaultyDocumentAsync(kind, target, CancellationToken.None);
            var folder = Path.Combine(Path.GetTempPath(), "InventoryPrint");
            Directory.CreateDirectory(folder);
            var safe = string.Concat((reference ?? "document").Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_'));
            path = Path.Combine(folder, $"faulty-{kind}-{safe}.html");
            await File.WriteAllBytesAsync(path, file.Content, CancellationToken.None);
        }))
        {
            Dialogs.OpenFile(path!);
            Announce(UserMessage.Success(L["FaultyDesk.Printed"], L.Format("FaultyDesk.Printed.Detail", path)), L["FaultyDesk.Printed"], reference);
        }
    }
}
