using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;
using Inventory.Desktop.Views.Components;

namespace Inventory.Desktop.ViewModels.Pages;

/// <summary>A figure on the workspace; <see cref="Value"/> is "—" when it could not be read (never a made-up zero).</summary>
public sealed partial class Metric(string labelKey, string captionKey, string glyph, PageKey target, object? parameter = null) : ObservableObject
{
    public string LabelKey { get; } = labelKey;

    public string CaptionKey { get; } = captionKey;

    public string Glyph { get; } = glyph;

    public PageKey Target { get; } = target;

    public object? Parameter { get; } = parameter;

    public string Label => Localization.Loc.Instance[LabelKey];

    public string Caption => Localization.Loc.Instance[CaptionKey];

    public string Tip => Localization.Loc.Instance.Has(LabelKey + ".Tip") ? Localization.Loc.Instance[LabelKey + ".Tip"] : Caption;

    [ObservableProperty]
    public partial string Value { get; set; } = "—";

    [ObservableProperty]
    public partial Tone Tone { get; set; } = Tone.Neutral;

    /// <summary>Tone when the figure is above zero (attention items are amber, not alarming red).</summary>
    public Tone AttentionTone { get; init; } = Tone.Warning;
}

/// <summary>A start-a-task shortcut (recognition over recall: the four everyday jobs, by name).</summary>
public sealed record TaskShortcut(string LabelKey, string HintKey, string Glyph, PageKey Target, string Shortcut)
{
    public string Label => Localization.Loc.Instance[LabelKey];

    public string Hint => Localization.Loc.Instance[HintKey];

    public string Tip => Localization.Loc.Instance.Has(LabelKey + ".Tip") ? Localization.Loc.Instance[LabelKey + ".Tip"] : Hint;
}

public sealed record RecentDocumentRow(Guid Id, string Number, string Kind, string Status, DateTime EffectiveAt, string Maker);

/// <summary>A task from the API's task list, worded for the user; <see cref="CanActNow"/> is decided by the API for the active profile.</summary>
public sealed record WorkRow(WorkTask Task)
{
    public bool IsUrgent => Task.IsUrgent;

    public string Workflow => WorkflowNames.ForTask(Task);

    private static Localization.Loc L => Localization.Loc.Instance;

    public string What => Task.Kind switch
    {
        "APPROVAL" => L.Format("Task.Approval", L["StepAction." + (Task.StepActionCode ?? "APPROVE")], Task.Reference),
        "DEMAND" => L.Format($"Task.Demand.{Task.ActionCode}", Task.Reference),
        "DISPATCH" => L.Format("Task.Dispatch", Task.Reference),
        "WEAPON_REGISTRATION" => L.Format($"Task.WeaponRegistration.{Task.ActionCode}", Task.Reference),
        "ACCEPTANCE" => L.Format("Task.Acceptance", Task.Reference),
        "SOP_REVIEW" => L.Format("Task.SopReview", Task.Reference),
        "TRANSFER" => L.Format($"Task.Transfer.{Task.ActionCode}", Task.Reference),
        "RETURN" => L.Format($"Task.Return.{Task.ActionCode}", Task.Reference, Task.Title ?? string.Empty),
        "DUTY" => L.Format($"Task.Duty.{Task.ActionCode}", Task.Reference, Task.Title ?? string.Empty),
        "ISSUE" => L.Format($"Task.Issue.{Task.ActionCode}", Task.Reference, Task.Title ?? string.Empty),
        "RECEIPT" => L.Format($"Task.Receipt.{Task.ActionCode}", Task.Reference, Task.Title ?? string.Empty),
        "FAULTY" => L.Format($"Task.Faulty.{Task.ActionCode}", Task.Reference),
        "OBSERVATION" => L.Format($"Task.Observation.{Task.ActionCode}", Task.Reference),
        "AMMUNITION" => L.Format("Task.Ammunition", L[$"Amm.Next.{Task.ActionCode}"], Task.Reference, Task.Title ?? string.Empty),
        var k when InspectionTaskRow.IsInspection(Task) => L.Format("Task.Inspection", L[$"Ins.Next.{Task.ActionCode}"], Task.Reference, Task.Title ?? L[$"Ins.Kind.{k}"]),
        _ => Task.Reference,
    };

    public string Where => Task.PortalCode is { } p ? L["Portal." + p] : string.Empty;

    public string Status => Task.CanActNow ? L["Task.Status.Now"] : L[InspectionTaskRow.IsInspection(Task) ? "Ins.Status.Following" : "Task.Status.Other"];
}

/// <summary>
/// "Home": the everyday tasks first, then the work waiting for the user, the figures of the working unit
/// and the few latest records. Every figure comes from the API for the selected unit; sections the
/// account may not read are not shown.
/// </summary>
public sealed partial class WorkspaceViewModel : PageViewModel
{
    public WorkspaceViewModel(PageContext context)
        : base(context)
    {
    }

    public override string TitleKey => "Nav.Workspace";

    public override string GroupKey => "Nav.Group.Workspace";

    public ObservableCollection<TaskShortcut> Tasks { get; } = [];

    public ObservableCollection<Metric> Metrics { get; } = [];

    public ObservableCollection<RecentDocumentRow> Recent { get; } = [];

    /// <summary>Work waiting for this user (from the API), actionable items first.</summary>
    public ObservableCollection<WorkRow> WorkItems { get; } = [];

    [ObservableProperty]
    public partial bool TasksAvailable { get; set; }

    /// <summary>"No pending work" is said only when the API answered with an empty list, never when it failed.</summary>
    [ObservableProperty]
    public partial bool ShowNoPending { get; set; }

    [ObservableProperty]
    public partial bool PendingUnavailable { get; set; }

    public bool CanTransact => Session.Can(Capability.RecordStock);

    /// <summary>The company-havildar profile: raises demands and indents but does not record stock; gets his own tasks and figures.</summary>
    private bool IsHavildar => Session.IsCompanyHavildar;

    public bool HasTasks => Tasks.Count > 0;

    public bool HasMetrics => Metrics.Count > 0;

    public bool CanSeeStock => Session.Can(Capability.StockView);

    public string UnitPath => Session.CurrentUnit is { } u ? Session.PathOf(u.Id) : string.Empty;

    public string Today => DateTime.Now.ToString("dddd, dd MMMM yyyy", L.Culture);

    public string Greeting => L.Format("Workspace.Greeting", Session.Username);

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        BuildTasks();
        BuildMetrics();
        OnPropertyChanged(nameof(HasMetrics));
        var work = Metrics.Select(m => LoadMetricAsync(m, ct)).ToList();
        work.Add(LoadWorkAsync(ct));
        if (Session.Can(Capability.StockView))
        {
            work.Add(LoadRecentAsync(ct));
        }

        await Task.WhenAll(work);
        return true;
    }

    private async Task LoadWorkAsync(CancellationToken ct)
    {
        WorkItems.Clear();
        try
        {
            foreach (var task in await Api.TasksAsync(ct))
            {
                WorkItems.Add(new WorkRow(task));
            }

            TasksAvailable = true;
        }
        catch (ApiException)
        {
            TasksAvailable = false; // the list is shown only when the API answered; never a made-up "nothing to do"
        }

        ShowNoPending = TasksAvailable && WorkItems.Count == 0;
        PendingUnavailable = !TasksAvailable;
    }

    [RelayCommand]
    private Task OpenWorkAsync(WorkRow? row) => row?.Task switch
    {
        null => Task.CompletedTask,
        { Kind: "ISSUE" } t => NavigateAsync(PageKey.IssueDesk, t.SubjectId),
        { Kind: "RECEIPT" } t => NavigateAsync(PageKey.Receipt, t.SubjectId),
        { Kind: "DUTY", ActionCode: "PREPARE_ISSUE" } t => NavigateAsync(PageKey.DutyDesk, t.SubjectId),
        { Kind: "DUTY", ActionCode: "CLOSE_DAY" } => NavigateAsync(PageKey.DutyDayClose),
        { Kind: "DUTY" } => NavigateAsync(PageKey.DutyVerification),
        { SubjectType: "dmd_demand" } t => NavigateAsync(PageKey.Demand, t.SubjectId),
        { Kind: "AMMUNITION" } t => NavigateAsync(PageKey.AmmunitionAccounts, new AmmunitionTarget(t.SubjectType, t.SubjectId)),
        { SubjectType: "rcp_weapon_registration" } t => NavigateAsync(PageKey.WeaponRegistrations, t.SubjectId),
        { Kind: "DISPATCH" } t => NavigateAsync(PageKey.IncomingDispatches, t.SubjectId),
        { Kind: "ACCEPTANCE" } => NavigateAsync(PageKey.Inspections),
        { Kind: "SOP_REVIEW" } => NavigateAsync(PageKey.Settings),
        { Kind: "TRANSFER" } t => NavigateAsync(PageKey.TransferDesk, t.SubjectId),
        { Kind: "RETURN" } t => NavigateAsync(PageKey.ReturnDesk, t.SubjectId),
        { Kind: "FAULTY" } t => NavigateAsync(PageKey.FaultyDesk, t.SubjectId),
        { Kind: "OBSERVATION" } => NavigateAsync(PageKey.Observations),
        { } t when InspectionTaskRow.IsInspection(t) => OpenInspectionTaskAsync(t),
        { SubjectType: "trx_document", Kind: not "APPROVAL" } t => NavigateAsync(PageKey.DocumentDetail, t.SubjectId),
        { Kind: "APPROVAL" } t => NavigateAsync(PageKey.Approvals, t.SubjectId),
        _ => NavigateAsync(PageKey.Approvals),
    };

    private Task OpenInspectionTaskAsync(WorkTask task)
    {
        var (key, parameter) = InspectionTaskRoute.For(task, Session.IsCoordinatorPortal);
        return NavigateAsync(key, parameter);
    }

    private void BuildTasks()
    {
        Tasks.Clear();
        if (IsHavildar)
        {
            if (Session.Can(Capability.DemandRaise))
            {
                Tasks.Add(new("Task.NewDemand", "Task.NewDemand.Hint", Glyphs.People, PageKey.HavPortal, string.Empty));
            }

            if (Session.Can(Capability.DutyRaise))
            {
                Tasks.Add(new("Task.DutyIndent", "Task.DutyIndent.Hint", Glyphs.Calendar, PageKey.DutyIndents, string.Empty));
            }

            if (Session.Can(Capability.IssueDesk) || Session.Can(Capability.HandoverWitness))
            {
                Tasks.Add(new("Task.Witness", "Task.Witness.Hint", Glyphs.Checklist, PageKey.IssueDesk, string.Empty));
            }

            if (Session.Can(Capability.StockView))
            {
                Tasks.Add(new("Task.CompanyStock", "Task.CompanyStock.Hint", Glyphs.Package, PageKey.StockPosition, string.Empty));
            }

            OnPropertyChanged(nameof(HasTasks));
            return;
        }

        if (!CanTransact)
        {
            OnPropertyChanged(nameof(HasTasks));
            return;
        }

        Tasks.Add(new("Nav.Receive", "Task.Receive.Hint", Glyphs.Receive, PageKey.Receive, "Ctrl+Shift+R"));
        Tasks.Add(new("Nav.Issue", "Task.Issue.Hint", Glyphs.Issue, PageKey.Issue, "Ctrl+Shift+I"));
        Tasks.Add(new("Nav.Return", "Task.Return.Hint", Glyphs.Return, PageKey.Return, "Ctrl+Shift+T"));
        Tasks.Add(new("Nav.Replace", "Task.Replace.Hint", Glyphs.Replace, PageKey.Replace, "Ctrl+Shift+P"));
        OnPropertyChanged(nameof(HasTasks));
    }

    private void BuildMetrics()
    {
        Metrics.Clear();
        if (IsHavildar)
        {
            if (Session.Can(Capability.DutyRaise))
            {
                Metrics.Add(new("Metric.ReturnsDue", "Metric.ReturnsDue.Caption", Glyphs.Return, PageKey.DutyIndents));
                Metrics.Add(new("Metric.IndentsWaiting", "Metric.IndentsWaiting.Caption", Glyphs.Calendar, PageKey.DutyIndents) { AttentionTone = Tone.Info });
                Metrics.Add(new("Metric.IndentsSentBack", "Metric.IndentsSentBack.Caption", Glyphs.Warning, PageKey.DutyIndents));
            }

            if (Session.Can(Capability.DemandRaise))
            {
                Metrics.Add(new("Metric.DemandsWaiting", "Metric.DemandsWaiting.Caption", Glyphs.People, PageKey.HavPortal) { AttentionTone = Tone.Info });
            }

            return;
        }

        if (Session.Can(Capability.ApprovalDecide))
        {
            Metrics.Add(new("Metric.Approvals", "Metric.Approvals.Caption", Glyphs.Approve, PageKey.Approvals));
        }

        if (Session.Can(Capability.StockView))
        {
            Metrics.Add(new("Metric.Submitted", "Metric.Submitted.Caption", "", PageKey.Transactions, "SUBMITTED"));
            Metrics.Add(new("Metric.Drafts", "Metric.Drafts.Caption", "", PageKey.Transactions, "DRAFT") { AttentionTone = Tone.Info });
            Metrics.Add(new("Metric.OnAssignment", "Metric.OnAssignment.Caption", Glyphs.Contact, PageKey.Assignments, "ACTIVE") { AttentionTone = Tone.Neutral });
        }

        if (Session.Can(Capability.ReconciliationView))
        {
            Metrics.Add(new("Metric.Discrepancies", "Metric.Discrepancies.Caption", Glyphs.Checklist, PageKey.Reconciliation) { AttentionTone = Tone.Danger });
        }

        if (Session.Can(Capability.MaintenanceView))
        {
            Metrics.Add(new("Metric.Defects", "Metric.Defects.Caption", Glyphs.Warning, PageKey.Maintenance));
        }
    }

    private async Task LoadMetricAsync(Metric metric, CancellationToken ct)
    {
        var one = new ListQuery(Take: 1, UnitId: UnitId);
        try
        {
            var total = metric.LabelKey switch
            {
                "Metric.ReturnsDue" => (await Api.DutyIssueLinesAsync(UnitId, "ISSUED,HANDED_OVER,RETURN_PREPARED", ct)).Count,
                "Metric.IndentsWaiting" => (await Api.DutyIndentsAsync(UnitId, ct)).Count(i => i.StatusCode == "RAISED"),
                "Metric.IndentsSentBack" => (await Api.DutyIndentsAsync(UnitId, ct)).Count(i => i.StatusCode is "RETURNED" or "REJECTED"),
                "Metric.DemandsWaiting" => (await Api.PermanentIssuesAsync(UnitId, ct)).Count(p => p.WaitingForRoleCode is not null && p.DemandStatusCode is not ("REJECTED" or "CANCELLED")),
                "Metric.Approvals" => (await Api.ApprovalsAsync(one with { Status = "PENDING" }, ct)).Total,
                "Metric.Submitted" => (await Api.DocumentsAsync(one with { Status = "SUBMITTED" }, ct)).Total,
                "Metric.Drafts" => (await Api.DocumentsAsync(one with { Status = "DRAFT" }, ct)).Total,
                "Metric.OnAssignment" => (await Api.AssignmentsAsync(one with { Status = "ACTIVE" }, ct)).Total,
                "Metric.Discrepancies" => (await Api.DiscrepanciesAsync(one with { Status = "OPEN" }, ct)).Total
                    + (await Api.DiscrepanciesAsync(one with { Status = "UNDER_INVESTIGATION" }, ct)).Total,
                "Metric.Defects" => (await Api.DefectsAsync(new ListQuery(Take: 1, Status: "OPEN"), ct)).Total,
                _ => (int?)null,
            };
            metric.Value = total?.ToString("N0", L.Culture) ?? "—";
            metric.Tone = total > 0 ? metric.AttentionTone : Tone.Neutral;
        }
        catch (ApiException)
        {
            metric.Value = "—"; // unknown, shown as unknown
        }
    }

    private async Task LoadRecentAsync(CancellationToken ct)
    {
        try
        {
            var page = await Api.DocumentsAsync(new ListQuery(Take: 4, Sort: "createdAt", Desc: true, UnitId: UnitId), ct);
            Recent.Clear();
            foreach (var d in page.Items)
            {
                Recent.Add(new RecentDocumentRow(d.Id, d.DocumentNumber, d.DocumentKindCode, d.StatusCode, d.EffectiveAt, Reference.UserLabel(d.MakerUserId, d.MakerName)));
            }
        }
        catch (ApiException)
        {
            Recent.Clear();
        }
    }

    [RelayCommand]
    private Task OpenTaskAsync(TaskShortcut? task) => task is null ? Task.CompletedTask : NavigateAsync(task.Target);

    [RelayCommand]
    private Task OpenMetricAsync(Metric? metric) => metric is null ? Task.CompletedTask : NavigateAsync(metric.Target, metric.Parameter);

    [RelayCommand]
    private Task OpenDocumentAsync(RecentDocumentRow? row) => row is null ? Task.CompletedTask : NavigateAsync(PageKey.DocumentDetail, row.Id);

    public override void OnLanguageChanged()
    {
        base.OnLanguageChanged();
        OnPropertyChanged(nameof(Today));
        OnPropertyChanged(nameof(Greeting));
        _ = LoadSafelyAsync(CancellationToken.None);
    }

    internal static string Invariant(int value) => value.ToString(CultureInfo.InvariantCulture);
}
