using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

public sealed record PeriodRow(PeriodListItem Period, string Unit)
{
    public bool IsOpen => Period.StatusCode == "OPEN";
}

/// <summary>
/// Accounting periods of the working unit: open the next period, close an open one, or request the
/// re-opening of a closed one (which goes for approval). The API decides every rule.
/// </summary>
public sealed partial class PeriodsViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.Periods";

    public override string GroupKey => "Nav.Group.Admin";

    public override string? SubtitleKey => "Periods.Subtitle";

    public ObservableCollection<PeriodRow> Periods { get; } = [];

    [ObservableProperty]
    public partial PeriodRow? Selected { get; set; }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var page = await Api.PeriodsAsync(new ListQuery(Take: 100, Sort: "startDate", Desc: true, UnitId: UnitId), ct);
        Periods.Clear();
        foreach (var p in page.Items)
        {
            Periods.Add(new PeriodRow(p, Reference.UnitName(p.UnitId)));
        }

        return Periods.Count > 0;
    }

    [RelayCommand]
    private async Task CreateNextAsync(CancellationToken ct)
    {
        if (!await Dialogs.ConfirmAsync(new ConfirmRequest(L["Periods.Next.Title"], L.Format("Periods.Next.Message", UnitName), L["Periods.Next.Confirm"])))
        {
            return;
        }

        if (await RunActionAsync(() => Api.CreateNextPeriodAsync(UnitId, ct)))
        {
            Announce(UserMessage.Success(L.Format("Periods.Next.Done", UnitName)), L.Format("Periods.Next.Done", UnitName));
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task CloseAsync(CancellationToken ct)
    {
        if (Selected is not { IsOpen: true } row || !await Dialogs.ConfirmAsync(new ConfirmRequest(L["Periods.Close.Title"],
                L.Format("Periods.Close.Message", Range(row)), L["Periods.Close.Confirm"], IsDestructive: true, Consequence: L["Periods.Close.Consequence"])))
        {
            return;
        }

        if (await RunActionAsync(() => Api.ClosePeriodAsync(row.Period.Id, ct)))
        {
            Announce(UserMessage.Success(L.Format("Periods.Closed", Range(row))), L.Format("Periods.Closed", Range(row)));
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private async Task RequestReopenAsync(CancellationToken ct)
    {
        if (Selected is not { IsOpen: false } row || !await Dialogs.ConfirmAsync(new ConfirmRequest(L["Periods.Reopen.Title"],
                L.Format("Periods.Reopen.Message", Range(row)), L["Periods.Reopen.Confirm"], Consequence: L["Workflow.Done.Waiting.Detail"])))
        {
            return;
        }

        if (await RunActionAsync(() => Api.RequestPeriodReopenAsync(row.Period.Id, ct)))
        {
            Announce(UserMessage.Success(L.Format("Periods.Reopen.Done", Range(row))), L.Format("Periods.Reopen.Done", Range(row)));
            await LoadSafelyAsync(ct);
        }
    }

    private string Range(PeriodRow row) => $"{row.Period.StartDate.ToString("dd MMM yyyy", L.Culture)} – {row.Period.EndDate.ToString("dd MMM yyyy", L.Culture)}";
}

public sealed record RuleRow(ApprovalRuleListItem Rule, string Action, string Scope, string Checkers)
{
    public bool IsCurrent => Rule.EffectiveTo is null || Rule.EffectiveTo >= DateOnly.FromDateTime(DateTime.Today);
}

/// <summary>
/// The approval matrix: which actions need approval, for which units, and by which role at each step.
/// A new rule for the same action and scope ends the previous one (API rule), so the history is kept.
/// </summary>
public sealed partial class ApprovalRulesViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.ApprovalRules";

    public override string GroupKey => "Nav.Group.Admin";

    public override string? SubtitleKey => "Rules.Subtitle";

    public ObservableCollection<RuleRow> Rules { get; } = [];

    public ObservableCollection<RoleListItem> Roles { get; } = [];

    public IReadOnlyList<CodeOption> Actions { get; } =
    [
        .. new[] { "RECEIPT", "ISSUE", "RETURN", "TRANSFER", "OWNERSHIP_TRANSFER", "CUSTODY_CHANGE", "DUTY_OUT", "DUTY_IN", "MAINTENANCE_OUT", "MAINTENANCE_IN",
            "ADJUSTMENT_INCREASE", "ADJUSTMENT_DECREASE", "WRITE_OFF", "REVERSAL", "OPENING_BALANCE", "IDENTIFIER_CORRECTION" }
            .Select(k => new CodeOption($"TRX.{k}", Localization.Loc.Instance[$"Kind.{k}"])),
        new("TRX.PERIOD_REOPEN", Localization.Loc.Instance["Action.TRX.PERIOD_REOPEN"]),
        new("MNT.INSPECTION", Localization.Loc.Instance["Action.MNT.INSPECTION"]),
        new("MNT.RETURN_TO_SERVICE", Localization.Loc.Instance["Action.MNT.RETURN_TO_SERVICE"]),
        new("REC.RESOLUTION", Localization.Loc.Instance["Action.REC.RESOLUTION"]),
        new("DMD.DEMAND", Localization.Loc.Instance["Action.DMD.DEMAND"]),
        new("PER.REGISTRATION", Localization.Loc.Instance["Action.PER.REGISTRATION"]),
    ];

    public IReadOnlyList<UnitListItem> Units => Session.Units;

    [ObservableProperty]
    public partial bool ShowHistory { get; set; }

    [ObservableProperty]
    public partial CodeOption? NewAction { get; set; }

    [ObservableProperty]
    public partial UnitListItem? NewScope { get; set; }

    [ObservableProperty]
    public partial bool NewRequiresApproval { get; set; } = true;

    [ObservableProperty]
    public partial RoleListItem? NewFirstRole { get; set; }

    [ObservableProperty]
    public partial RoleListItem? NewSecondRole { get; set; }

    [ObservableProperty]
    public partial DateTime? NewEffectiveFrom { get; set; } = DateTime.Today;

    [ObservableProperty]
    public partial string? NewRemarks { get; set; }

    private IReadOnlyList<ApprovalRuleListItem> _rules = [];

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        _rules = await Api.ApprovalRulesAsync(ct);
        var roles = await Api.RolesAsync(new ListQuery(Take: 200, Sort: "name"), ct);
        Roles.Clear();
        foreach (var r in roles.Items.Where(r => r.IsActive))
        {
            Roles.Add(r);
        }

        NewFirstRole ??= Roles.FirstOrDefault(r => r.RoleCode == "APPROVER");
        Fill();
        return Rules.Count > 0;
    }

    partial void OnShowHistoryChanged(bool value) => Fill();

    private void Fill()
    {
        var actions = Actions.Where(a => a.Code is not null).ToDictionary(a => a.Code!, a => a.Label);
        Rules.Clear();
        foreach (var r in _rules)
        {
            var row = new RuleRow(r, actions.GetValueOrDefault(r.ActionCode, r.ActionCode),
                r.ScopeUnitId is { } s ? Session.PathOf(s) + (r.IncludeSubunits ? " " + L["Roles.AndBelow"] : string.Empty) : L["Rules.AllUnits"],
                !r.RequiresApproval ? L["Rules.NoApproval"] : string.Join(" → ", r.Steps.Select(st => st.RequiredRoleCode ?? L["Rules.Appointment"])));
            if (ShowHistory || row.IsCurrent)
            {
                Rules.Add(row);
            }
        }
    }

    [RelayCommand]
    private async Task CreateAsync(CancellationToken ct)
    {
        if (NewAction?.Code is null || NewEffectiveFrom is null || (NewRequiresApproval && NewFirstRole is null))
        {
            ActionMessage = UserMessage.Validation(L["Rules.Problem.Create"]);
            return;
        }

        var steps = !NewRequiresApproval ? new List<ApprovalStepInput>()
            : new[] { NewFirstRole, NewSecondRole }.OfType<RoleListItem>().Select(r => new ApprovalStepInput(r.Id, null)).ToList();
        var scope = NewScope is null ? L["Rules.AllUnits"] : Session.PathOf(NewScope.Id);
        var description = NewRequiresApproval ? string.Join(" → ", steps.Select(s => Roles.First(r => r.Id == s.RequiredRoleId).Name)) : L["Rules.NoApproval"];
        if (!await Dialogs.ConfirmAsync(new ConfirmRequest(L["Rules.Create.Title"], L.Format("Rules.Create.Message", NewAction.Label, scope), L["Rules.Create.Confirm"],
                [new(L["Rules.Field.Checkers"], description), new(L["Roles.From"], NewEffectiveFrom.Value.ToString("dd MMM yyyy", L.Culture))],
                Consequence: L["Rules.Create.Consequence"])))
        {
            return;
        }

        if (await RunActionAsync(() => Api.CreateApprovalRuleAsync(new CreateApprovalRule(NewAction.Code, NewScope?.Id, true, NewRequiresApproval,
                DateOnly.FromDateTime(NewEffectiveFrom.Value), steps, string.IsNullOrWhiteSpace(NewRemarks) ? null : NewRemarks.Trim()), ct)))
        {
            Announce(UserMessage.Success(L.Format("Rules.Created", NewAction.Label)), L.Format("Rules.Created", NewAction.Label));
            NewRemarks = null;
            await LoadSafelyAsync(ct);
        }
    }
}
