using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

public sealed record DemandRow(DemandListItem Demand, string Unit, string Maker, string? IssueStage = null)
{
    public bool IsUrgent => Demand.IsUrgent;

    public string Workflow => WorkflowNames.ForCode(IssueStage is null ? "DMD.DEMAND" : "DMD.PERMANENT_ISSUE");

    public string Created => Demand.CreatedAt.ToLocalTime().ToString("dd MMM yyyy, HHmm' Hrs'", Localization.Loc.Instance.Culture);
}

/// <summary>An editable demand line: an active item type and a whole positive quantity.</summary>
public sealed partial class DemandLineEditor : ObservableObject
{
    [ObservableProperty]
    public partial ItemTypeListItem? Item { get; set; }

    [ObservableProperty]
    public partial string? Quantity { get; set; }

    [ObservableProperty]
    public partial string? Remarks { get; set; }

    public int? ParsedQuantity => int.TryParse(Quantity?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var q) && q > 0 ? q : null;
}

/// <summary>Shared line editing for new and returned demands; only input checks that save a round trip are made here.</summary>
public abstract partial class DemandEditingViewModel(PageContext context) : PageViewModel(context)
{
    public IReadOnlyList<ItemTypeListItem> ItemTypes => Reference.ItemTypes.Where(i => i.IsActive).OrderBy(i => i.Nomenclature, StringComparer.CurrentCultureIgnoreCase).ToList();

    public ObservableCollection<DemandLineEditor> EditLines { get; } = [];

    public ObservableCollection<string> Problems { get; } = [];

    [ObservableProperty]
    public partial string? Purpose { get; set; }

    [ObservableProperty]
    public partial DateTime? RequiredBy { get; set; }

    [ObservableProperty]
    public partial string? EditRemarks { get; set; }

    [RelayCommand]
    private void AddLine() => EditLines.Add(new DemandLineEditor());

    [RelayCommand]
    private void RemoveLine(DemandLineEditor? line)
    {
        if (line is not null)
        {
            EditLines.Remove(line);
        }
    }

    /// <summary>Collects the lines, recording problems for missing items, bad quantities or duplicates.</summary>
    protected List<DemandLineInput>? CollectLines()
    {
        Problems.Clear();
        if (string.IsNullOrWhiteSpace(Purpose))
        {
            Problems.Add(L["Demand.Problem.Purpose"]);
        }

        var lines = new List<DemandLineInput>();
        var seen = new HashSet<Guid>();
        var no = 0;
        foreach (var line in EditLines)
        {
            no++;
            if (line.Item is null)
            {
                Problems.Add(L.Format("Demand.Problem.Item", no));
            }
            else if (!seen.Add(line.Item.Id))
            {
                Problems.Add(L.Format("Demand.Problem.Twice", no));
            }

            if (line.ParsedQuantity is not { } q)
            {
                Problems.Add(L.Format("Demand.Problem.Quantity", no));
            }
            else if (line.Item is not null)
            {
                lines.Add(new DemandLineInput(line.Item.Id, q, string.IsNullOrWhiteSpace(line.Remarks) ? null : line.Remarks.Trim()));
            }
        }

        if (EditLines.Count == 0)
        {
            Problems.Add(L["Demand.Problem.Lines"]);
        }

        return Problems.Count == 0 ? lines : null;
    }

    protected static DateOnly? ToDate(DateTime? value) => value is { } d ? DateOnly.FromDateTime(d) : null;
}

/// <summary>
/// Demands of the working unit (and the units below it), and raising a new demand as a draft. A
/// demand is a request: it never changes stock. The chain it then follows is configured on the API.
/// </summary>
public sealed partial class DemandsViewModel(PageContext context) : DemandEditingViewModel(context)
{
    private string _attempt = Guid.NewGuid().ToString("N");

    public override string TitleKey => "Nav.Demands";

    public override string GroupKey => "Nav.Group.Demands";

    public override string? SubtitleKey => "Demands.Subtitle";

    public ObservableCollection<DemandRow> Demands { get; } = [];

    public IReadOnlyList<string> Statuses { get; } = ["ALL", "DRAFT", "SUBMITTED", "RETURNED", "APPROVED", "DISPATCHED", "RECEIVED", "REJECTED", "CANCELLED"];

    public bool CanRaise => Session.Can(Capability.DemandRaise);

    [ObservableProperty]
    public partial string? StatusFilter { get; set; } = "ALL";

    [ObservableProperty]
    public partial DemandRow? Selected { get; set; }

    [ObservableProperty]
    public partial bool IsCreating { get; set; }

    partial void OnStatusFilterChanged(string? value) => _ = LoadSafelyAsync(CancellationToken.None);

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var page = await Api.DemandsAsync(UnitId, StatusFilter is null or "ALL" ? null : StatusFilter, ct);
        // A permanent-issue demand also has a W1 stage (e.g. PENDING-RETURN); the plain demand status only says Received.
        var stages = new Dictionary<Guid, string>();
        try
        {
            foreach (var issue in await Api.PermanentIssuesAsync(UnitId, ct))
            {
                stages[issue.DemandId] = L["IssueStage." + issue.StageCode];
            }
        }
        catch (ApiException)
        {
            // This user may not read permanent issues (403): the list then shows the plain status only.
        }

        Demands.Clear();
        foreach (var d in page.Items)
        {
            Demands.Add(new DemandRow(d, Reference.UnitName(d.UnitId), Reference.UserLabel(d.MakerUserId, d.MakerName), stages.GetValueOrDefault(d.Id)));
        }

        return Demands.Count > 0 || CanRaise;
    }

    [RelayCommand]
    private void StartNew()
    {
        Purpose = null;
        RequiredBy = null;
        EditRemarks = null;
        EditLines.Clear();
        EditLines.Add(new DemandLineEditor());
        Problems.Clear();
        _attempt = Guid.NewGuid().ToString("N");
        IsCreating = true;
    }

    [RelayCommand]
    private void CancelNew() => IsCreating = false;

    /// <summary>Saves the demand as a draft (not yet sent); the detail page then offers to send it.</summary>
    [RelayCommand]
    private async Task CreateAsync(CancellationToken ct)
    {
        if (CollectLines() is not { } lines)
        {
            return;
        }

        DemandCreated? created = null;
        if (await RunActionAsync(async () => created = await Api.CreateDemandAsync(
                new CreateDemand(UnitId, Purpose!.Trim(), lines, ToDate(RequiredBy), string.IsNullOrWhiteSpace(EditRemarks) ? null : EditRemarks.Trim()), ct, _attempt)))
        {
            IsCreating = false;
            Announce(UserMessage.Success(L.Format("Demand.Created", created!.DemandNumber), L["Demand.Created.Detail"]), L.Format("Demand.Created", created.DemandNumber), created.DemandNumber);
            await NavigateAsync(PageKey.Demand, created.DemandId);
        }
    }

    [RelayCommand]
    private Task OpenAsync(DemandRow? row) => (row ?? Selected) is { } r ? NavigateAsync(PageKey.Demand, r.Demand.Id) : Task.CompletedTask;
}

public sealed record DemandStageRow(DemandStageView Stage, bool IsCurrentRequest)
{
    public string Action => Localization.Loc.Instance["StepAction." + Stage.StepActionCode];

    public string Role => Stage.RequiredRoleName ?? Stage.RequiredRoleCode ?? "—";

    public string Portal => Stage.PortalCode is { } p ? Localization.Loc.Instance["Portal." + p] : "—";

    public string Decision => Stage.DecisionCode is { } d ? Localization.Loc.Instance["Decision." + d] : IsCurrentRequest ? Localization.Loc.Instance["Decision.PENDING"] : "—";

    public string When => Stage.DecidedAt?.ToLocalTime().ToString("dd MMM yyyy, HHmm' Hrs'", Localization.Loc.Instance.Culture) ?? string.Empty;
}

public sealed record DemandEventRow(DemandEventView Event)
{
    public string What => Localization.Loc.Instance["DemandEvent." + Event.EventCode];

    public string When => Event.OccurredAt.ToLocalTime().ToString("dd MMM yyyy, HHmm' Hrs'", Localization.Loc.Instance.Culture);
}

/// <summary>
/// One demand from raising to receipt: its lines, every stage of its chain (with who decided and
/// why), its history, and the next step computed by the API. Actions appear only when the API says
/// this user can take them; the API checks them again.
/// </summary>
public sealed partial class DemandViewModel(PageContext context) : DemandEditingViewModel(context)
{
    private Guid _id;
    private string _attempt = Guid.NewGuid().ToString("N");

    public override string TitleKey => "Demand.Title";

    public override string GroupKey => "Nav.Group.Demands";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMaker), nameof(IsEditable), nameof(DecideLabel), nameof(SimulatedText))]
    public partial DemandDetail? Detail { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDecide), nameof(CanSubmit), nameof(CanDispatch), nameof(CanReceive), nameof(DecideLabel), nameof(CanForward))]
    public partial GuidanceView? Guide { get; set; }

    [ObservableProperty]
    public partial bool IsEditing { get; set; }

    public ObservableCollection<DemandStageRow> Stages { get; } = [];

    public ObservableCollection<DemandEventRow> Events { get; } = [];

    public bool IsMaker => Detail?.Demand.MakerUserId == Session.UserId;

    public bool IsEditable => Detail?.Demand.StatusCode is "DRAFT" or "RETURNED" && IsMaker;

    public bool CanSubmit => IsEditable && Guide?.CanActNow == true;

    public bool CanDecide => Guide is { CanActNow: true, Guidance.NextActionCode: "DECIDE" };

    public bool CanDispatch => Guide?.Guidance.NextActionCode == "DISPATCH" && Session.Can(Capability.RecordStock);

    public bool CanForward => !IsPermanentIssue && Guide is { CanActNow: true, Guidance.NextActionCode: "FORWARD" };

    public string? SimulatedText => Detail?.External is { } x
        ? L.Format("Demand.External.Done", x.Reference, x.ForwardedByName ?? "—", x.AuthorisedAt.ToLocalTime().ToString("dd MMM yyyy, HHmm' Hrs'", L.Culture))
        : null;

    public bool CanReceive => Guide is { CanActNow: true, Guidance.NextActionCode: "RECEIVE" };

    /// <summary>The button names the step's own action (verify, prepare, review, approve, authorise), never a generic "approve".</summary>
    public string DecideLabel => Guide?.Guidance.StepActionCode is { } a ? L[$"StepAction.Do.{a}"] : L["StepAction.Do.APPROVE"];

    public override Task OnNavigatedToAsync(object? parameter, CancellationToken ct)
    {
        if (parameter is Guid id)
        {
            _id = id;
        }

        return base.OnNavigatedToAsync(parameter, ct);
    }

    /// <summary>Soldier, item, entitlement and what the soldier already holds, when this demand is a permanent issue (W1); empty for an ordinary unit demand.</summary>
    [ObservableProperty]
    public partial string? PermanentIssueText { get; set; }

    /// <summary>True for a permanent-issue (W1) demand: it follows its own chain, so the ordinary demand guidance and stages are replaced by its own steps and timeline.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanForward))]
    public partial bool IsPermanentIssue { get; set; }

    public ObservableCollection<IssueStageRow> IssueStages { get; } = [];

    /// <summary>The permanent-issue chain as the horizontal process bar (W1): approved stage order, with done / current / upcoming.</summary>
    public ObservableCollection<StageStep> IssueSteps { get; } = [];

    /// <summary>Soldier, item, entitlement and handover people as label/value facts (replaces the dense text block).</summary>
    public ObservableCollection<IssueFact> IssueFacts { get; } = [];

    /// <summary>Current stage label when the demand is off the main chain (returned to HAV, cancelled, expired); null otherwise.</summary>
    [ObservableProperty]
    public partial string? IssueOffChainText { get; set; }

    public ObservableCollection<IssueEventRow> IssueEvents { get; } = [];

    private async Task LoadPermanentIssueAsync(CancellationToken ct)
    {
        PermanentIssueText = null;
        IsPermanentIssue = false;
        IssueStages.Clear();
        IssueEvents.Clear();
        IssueSteps.Clear();
        IssueFacts.Clear();
        IssueOffChainText = null;
        try
        {
            var pi = await Api.PermanentIssueAsync(_id, ct);
            IsPermanentIssue = true;
            foreach (var stage in pi.Stages)
            {
                IssueStages.Add(new IssueStageRow(stage));
            }

            foreach (var e in pi.Events.OrderBy(e => e.OccurredAt))
            {
                IssueEvents.Add(new IssueEventRow(e));
            }

            BuildIssueSteps(pi);
            PermanentIssueText = IssueDetailText.Summarise(pi)
                + Environment.NewLine + L.Format("Hav.HeldOfType", pi.HeldOfSameType)
                + (pi.Item.IdenticalItemHeld ? Environment.NewLine + L["Issue.Flag.Duplicate"] : string.Empty);
        }
        catch (ApiException)
        {
            // Not a permanent issue (404), or this user may not read it (403): the ordinary demand page stays as it is.
        }
    }

    private static readonly string[] IssueChain =
    [
        "RAISED", "VERIFIED-COY", "COY-APPROVED", "RESERVED", "QM-CLEARED", "SM-VERIFIED", "2IC-REVIEWED", "CO-APPROVED",
        "ISV-DRAFT", "ARMOURER-CONFIRMED", "VERIFIED", "ACKNOWLEDGED", "ISSUED",
    ];

    private void BuildIssueSteps(PermanentIssueDetail pi)
    {
        var code = pi.Item.StageCode;
        // Issued, outstanding and closed are all "after Issued": the whole chain is done.
        var current = code is "PENDING-RETURN" or "CLOSED" ? IssueChain.Length : Array.IndexOf(IssueChain, code);
        var offChain = current < 0;
        for (var i = 0; i < IssueChain.Length; i++)
        {
            var state = offChain ? "Upcoming" : i < current || current == IssueChain.Length ? "Done" : i == current ? "Current" : "Upcoming";
            IssueSteps.Add(new StageStep(L["IssueStage." + IssueChain[i]], state));
        }

        IssueOffChainText = offChain ? L["IssueStage." + code] : null;

        var d = pi;
        IssueFacts.Add(new IssueFact(L["Hav.Field.Soldier"], $"{d.Item.PersonName} ({d.Item.PersonnelNumber})"));
        IssueFacts.Add(new IssueFact(L["Column.Item"], d.Item.ItemName));
        IssueFacts.Add(new IssueFact(L["Hav.Field.Basis"], d.EntitlementBasis));
        IssueFacts.Add(new IssueFact(L["Hav.Entitlement"],
            $"{L["Entitlement." + d.Entitlement.StatusCode]} ({d.Entitlement.Held}/{(d.Entitlement.Authorised?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "—")})"));
        var held = HeldOfTypeView.Of(d);
        IssueFacts.Add(new IssueFact(L["Hav.Col.OnCharge"], held.Text, held.Tone));
        if (d.Order?.OrderNumber is { } order)
        {
            IssueFacts.Add(new IssueFact(L["Hav.Order"], $"{order} ({d.Order.StatusCode})"));
        }

        if (d.Reservation is { StateCode: "ACTIVE" or "CONSUMED" } r)
        {
            IssueFacts.Add(new IssueFact(L["Hav.Reserved"], r.SerialNumber));
        }

        if (d.Handover is { StatusCode: not "CANCELLED" } h)
        {
            IssueFacts.Add(new IssueFact(L["Hav.Voucher"], $"{h.VoucherNumber} ({h.StatusCode})"));
            IssueFacts.Add(new IssueFact(L["Hav.Handover.People"], $"{h.PreparedByName ?? "—"} / {h.ArmourerName ?? "—"} / {h.VerifiedByName ?? "—"} / {h.AcknowledgementRecordedByName ?? "—"} / {h.WitnessName ?? "—"} / {h.AccountedByName ?? "—"}"));
        }
    }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        Detail = await Api.DemandAsync(_id, ct);
        await LoadPermanentIssueAsync(ct);
        Guide = new GuidanceView(await Api.GuidanceAsync("dmd_demand", _id, ct));
        Stages.Clear();
        foreach (var stage in Detail.Stages)
        {
            Stages.Add(new DemandStageRow(stage, stage.ApprovalRequestId == Detail.Demand.ApprovalRequestId));
        }

        Events.Clear();
        foreach (var e in Detail.Events)
        {
            Events.Add(new DemandEventRow(e));
        }

        OnPropertyChanged(nameof(Title));
        return true;
    }

    public override string? SubtitleKey => null;

    [RelayCommand]
    private void StartEdit()
    {
        if (Detail is null)
        {
            return;
        }

        Purpose = Detail.Demand.Purpose;
        RequiredBy = Detail.Demand.RequiredBy?.ToDateTime(TimeOnly.MinValue);
        EditRemarks = Detail.Remarks;
        EditLines.Clear();
        foreach (var line in Detail.Lines)
        {
            EditLines.Add(new DemandLineEditor { Item = ItemTypes.FirstOrDefault(i => i.Id == line.ItemTypeId), Quantity = line.Quantity.ToString(CultureInfo.InvariantCulture), Remarks = line.Remarks });
        }

        Problems.Clear();
        IsEditing = true;
    }

    [RelayCommand]
    private void CancelEdit() => IsEditing = false;

    [RelayCommand]
    private async Task SaveAsync(CancellationToken ct)
    {
        if (CollectLines() is not { } lines)
        {
            return;
        }

        if (await RunActionAsync(() => Api.UpdateDemandAsync(_id, new UpdateDemand(Purpose!.Trim(), lines, ToDate(RequiredBy), string.IsNullOrWhiteSpace(EditRemarks) ? null : EditRemarks.Trim()), ct)))
        {
            IsEditing = false;
            Announce(UserMessage.Success(L.Format("Demand.Saved", Detail!.Demand.DemandNumber)));
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task SubmitAsync(CancellationToken ct)
    {
        if (Detail is null || !await Dialogs.ConfirmAsync(new ConfirmRequest(L["Demand.Submit.Title"], L.Format("Demand.Submit.Message", Detail.Demand.DemandNumber), L["Demand.Submit.Confirm"],
                Consequence: L["Demand.Submit.Consequence"])))
        {
            return;
        }

        if (await RunActionAsync(() => Api.SubmitDemandAsync(_id, ct, $"{_attempt}:submit")))
        {
            _attempt = Guid.NewGuid().ToString("N");
            await LoadSafelyAsync(ct);
            Announce(UserMessage.Success(L.Format("Demand.Submitted", Detail!.Demand.DemandNumber), Guide?.Pending), L.Format("Demand.Submitted", Detail.Demand.DemandNumber), Detail.Demand.DemandNumber);
        }
    }

    [RelayCommand]
    private async Task CancelDemandAsync(CancellationToken ct)
    {
        if (Detail is null || await Dialogs.PromptAsync(new PromptRequest(L["Demand.Cancel.Title"], L.Format("Demand.Cancel.Message", Detail.Demand.DemandNumber), L["Common.Reason"],
                L["Demand.Cancel.Confirm"], IsDestructive: true)) is not { } reason)
        {
            return;
        }

        if (await RunActionAsync(() => Api.CancelDemandAsync(_id, reason, ct)))
        {
            Announce(UserMessage.Success(L.Format("Demand.Cancelled", Detail.Demand.DemandNumber)));
            await LoadSafelyAsync(ct);
        }
    }

    /// <summary>Decides the current stage with its own action (the API checks the profile, scope and maker-checker).</summary>
    [RelayCommand]
    private async Task DecideAsync(CancellationToken ct)
    {
        if (Detail?.Demand.ApprovalRequestId is not { } requestId || Guide is null
            || !await Dialogs.ConfirmAsync(new ConfirmRequest(DecideLabel, L.Format("Demand.Decide.Message", DecideLabel, Detail.Demand.DemandNumber), DecideLabel)))
        {
            return;
        }

        await DecideWithAsync(requestId, "APPROVED", null, ct);
    }

    [RelayCommand]
    private async Task ReturnForCorrectionAsync(CancellationToken ct)
    {
        if (Detail?.Demand.ApprovalRequestId is not { } requestId
            || await Dialogs.PromptAsync(new PromptRequest(L["Demand.Return.Title"], L.Format("Demand.Return.Message", Detail.Demand.DemandNumber), L["Common.Reason"], L["Demand.Return.Confirm"])) is not { } reason)
        {
            return;
        }

        await DecideWithAsync(requestId, "RETURNED", reason, ct);
    }

    [RelayCommand]
    private async Task RejectAsync(CancellationToken ct)
    {
        if (Detail?.Demand.ApprovalRequestId is not { } requestId
            || await Dialogs.PromptAsync(new PromptRequest(L["Demand.Reject.Title"], L.Format("Demand.Reject.Message", Detail.Demand.DemandNumber), L["Common.Reason"], L["Demand.Reject.Confirm"],
                IsDestructive: true)) is not { } reason)
        {
            return;
        }

        await DecideWithAsync(requestId, "REJECTED", reason, ct);
    }

    private async Task DecideWithAsync(Guid requestId, string decision, string? reason, CancellationToken ct)
    {
        if (await RunActionAsync(() => Api.DecideAsync(requestId, decision, reason, ct, $"{_attempt}:{decision}")))
        {
            _attempt = Guid.NewGuid().ToString("N");
            var number = Detail!.Demand.DemandNumber;
            await LoadSafelyAsync(ct);
            Announce(UserMessage.Success(L.Format($"Demand.Decided.{decision}", number), Guide?.Pending), L.Format($"Demand.Decided.{decision}", number), number);
        }
    }

    /// <summary>Records Brigade's forwarding; the higher formation's answer is SIMULATED and says so before the user confirms.</summary>
    [RelayCommand]
    private async Task ForwardAsync(CancellationToken ct)
    {
        if (Detail is null || !await Dialogs.ConfirmAsync(new ConfirmRequest(L["Demand.Forward"], L.Format("Demand.Forward.Message", Detail.Demand.DemandNumber), L["Demand.Forward"],
                Consequence: L["Demand.External.Notice"])))
        {
            return;
        }

        if (await RunActionAsync(() => Api.ForwardDemandExternalAsync(_id, ct)))
        {
            Announce(UserMessage.Success(L.Format("Demand.Forwarded", Detail.Demand.DemandNumber), L["Demand.External.Notice"]));
            await LoadSafelyAsync(ct);
        }
    }

    /// <summary>Opens the dispatch form for this demand (the dispatch is a separate stock transaction).</summary>
    [RelayCommand]
    private Task CreateDispatchAsync() => NavigateAsync(PageKey.Dispatch, _id);

    /// <summary>Links an already posted dispatch, found by its record number.</summary>
    [RelayCommand]
    private async Task LinkDispatchAsync(CancellationToken ct)
    {
        if (Detail is null || await Dialogs.PromptAsync(new PromptRequest(L["Demand.Link.Title"], L["Demand.Link.Message"], L["Demand.Link.Number"], L["Demand.Link.Confirm"])) is not { } number)
        {
            return;
        }

        await RunActionAsync(async () =>
        {
            var found = (await Api.DocumentsAsync(new ListQuery(Take: 5, Kind: "TRANSFER", Search: number.Trim()), ct)).Items
                .FirstOrDefault(d => string.Equals(d.DocumentNumber, number.Trim(), StringComparison.OrdinalIgnoreCase));
            if (found is null)
            {
                ActionMessage = new UserMessage(L.Format("Demand.Link.NotFound", number.Trim()), null, null, MessageSeverity.Warning);
                return;
            }

            await Api.LinkDispatchAsync(_id, found.Id, ct);
            Announce(UserMessage.Success(L.Format("Demand.Linked", found.DocumentNumber, Detail.Demand.DemandNumber)));
            await LoadSafelyAsync(ct);
        });
    }

    [RelayCommand]
    private Task ReceiveAsync() => NavigateAsync(PageKey.IncomingDispatches);

    [RelayCommand]
    private Task OpenDocumentAsync(DemandEventRow? row) => row?.Event.DocumentId is { } id ? NavigateAsync(PageKey.DocumentDetail, id) : Task.CompletedTask;
}
