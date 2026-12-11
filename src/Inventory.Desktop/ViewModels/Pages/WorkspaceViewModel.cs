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
}

/// <summary>One item's split across in store / out on duty / away for maintenance (owned by the unit).</summary>
public sealed record StockSplitRow(string Item, string Code, int InStore, int OutOnDuty, int Away, int Total, double MaxTotal)
{
    public double InStoreWidth => Total == 0 ? 0 : 240.0 * InStore / MaxTotal;

    public double OutWidth => Total == 0 ? 0 : 240.0 * OutOnDuty / MaxTotal;

    public double AwayWidth => Total == 0 ? 0 : 240.0 * Away / MaxTotal;
}

public sealed record RecentDocumentRow(Guid Id, string Number, string Kind, string Status, DateTime EffectiveAt, string Maker);

/// <summary>A task from the API's task list, worded for the user; <see cref="CanActNow"/> is decided by the API for the active profile.</summary>
public sealed record WorkRow(WorkTask Task)
{
    private static Localization.Loc L => Localization.Loc.Instance;

    public string What => Task.Kind switch
    {
        "APPROVAL" => L.Format("Task.Approval", L["StepAction." + (Task.StepActionCode ?? "APPROVE")], Task.Reference),
        "DEMAND" => L.Format($"Task.Demand.{Task.ActionCode}", Task.Reference),
        "DISPATCH" => L.Format("Task.Dispatch", Task.Reference),
        "ACCEPTANCE" => L.Format("Task.Acceptance", Task.Reference),
        _ => Task.Reference,
    };

    public string Where => Task.PortalCode is { } p ? L["Portal." + p] : string.Empty;

    public string Status => Task.CanActNow ? L["Task.Status.Now"] : Task.SwitchToUserRoleId is not null ? L["Task.Status.Switch"] : L["Task.Status.Other"];

    public bool CanSwitch => !Task.CanActNow && Task.SwitchToUserRoleId is not null;
}

/// <summary>
/// "My workspace": the everyday tasks first, then what needs attention in the working unit, the
/// unit's stock split, recent records and this session's activity. Every figure comes from the API
/// for the selected unit; sections the account may not read are not shown.
/// </summary>
public sealed partial class WorkspaceViewModel : PageViewModel
{
    public WorkspaceViewModel(PageContext context)
        : base(context)
    {
        Activity = context.Feed.Activity;
    }

    public override string TitleKey => "Nav.Workspace";

    public override string GroupKey => "Nav.Group.Workspace";

    public ObservableCollection<TaskShortcut> Tasks { get; } = [];

    public ObservableCollection<Metric> Metrics { get; } = [];

    public ObservableCollection<StockSplitRow> StockSplit { get; } = [];

    public ObservableCollection<RecentDocumentRow> Recent { get; } = [];

    public ObservableCollection<ActivityEntry> Activity { get; }

    public ObservableCollection<string> Access { get; } = [];

    /// <summary>Work waiting for this user (from the API), actionable items first.</summary>
    public ObservableCollection<WorkRow> WorkItems { get; } = [];

    [ObservableProperty]
    public partial bool TasksAvailable { get; set; }

    public string ProfileText => Session.ActiveGrant is { } g ? L.Format("Workspace.Profile", g.RoleName, L["Portal." + g.PortalCode]) : L["Profile.None"];

    [ObservableProperty]
    public partial string StockSummary { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool StockAvailable { get; set; }

    public bool CanTransact => Session.Can(Capability.RecordStock);

    public bool CanSeeStock => Session.Can(Capability.StockView);

    public string UnitPath => Session.CurrentUnit is { } u ? Session.PathOf(u.Id) : string.Empty;

    public string Today => DateTime.Now.ToString("dddd, dd MMMM yyyy", L.Culture);

    public string Greeting => L.Format("Workspace.Greeting", Session.Username);

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        BuildTasks();
        BuildAccess();
        BuildMetrics();
        var work = Metrics.Select(m => LoadMetricAsync(m, ct)).ToList();
        work.Add(LoadWorkAsync(ct));
        if (Session.Can(Capability.StockView))
        {
            work.Add(LoadStockAsync(ct));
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
    }

    [RelayCommand]
    private Task OpenWorkAsync(WorkRow? row) => row?.Task switch
    {
        null => Task.CompletedTask,
        { SubjectType: "dmd_demand" } t => NavigateAsync(PageKey.Demand, t.SubjectId),
        { Kind: "DISPATCH" } => NavigateAsync(PageKey.IncomingDispatches),
        { Kind: "ACCEPTANCE" } => NavigateAsync(PageKey.Inspections),
        { SubjectType: "trx_document", Kind: not "APPROVAL" } t => NavigateAsync(PageKey.DocumentDetail, t.SubjectId),
        _ => NavigateAsync(PageKey.Approvals),
    };

    [RelayCommand]
    private void SwitchForWork(WorkRow? row)
    {
        if (row?.Task.SwitchToUserRoleId is { } id)
        {
            Session.RequestProfileSwitch(id);
        }
    }

    private void BuildTasks()
    {
        Tasks.Clear();
        if (!CanTransact)
        {
            return;
        }

        Tasks.Add(new("Nav.Receive", "Task.Receive.Hint", Glyphs.Receive, PageKey.Receive, "Ctrl+Shift+R"));
        Tasks.Add(new("Nav.Issue", "Task.Issue.Hint", Glyphs.Issue, PageKey.Issue, "Ctrl+Shift+I"));
        Tasks.Add(new("Nav.Return", "Task.Return.Hint", Glyphs.Return, PageKey.Return, "Ctrl+Shift+T"));
        Tasks.Add(new("Nav.Replace", "Task.Replace.Hint", Glyphs.Replace, PageKey.Replace, "Ctrl+Shift+P"));
    }

    private void BuildAccess()
    {
        Access.Clear();
        foreach (var capability in Enum.GetValues<Capability>().Where(Session.Can))
        {
            Access.Add(L[$"Access.{capability}"]);
        }

        if (Access.Count == 0)
        {
            Access.Add(L["Access.None"]);
        }
    }

    private void BuildMetrics()
    {
        Metrics.Clear();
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

    private async Task LoadStockAsync(CancellationToken ct)
    {
        try
        {
            var lines = await Api.OwnedStockPositionAsync(UnitId, ct);
            var top = lines.OrderByDescending(l => l.Total).Take(8).ToList();
            var max = Math.Max(1, top.Count == 0 ? 1 : top.Max(l => l.Total));
            StockSplit.Clear();
            foreach (var l in top)
            {
                StockSplit.Add(new StockSplitRow(l.Nomenclature, l.ItemCode, l.InStore, l.OutOnDuty, l.AwayForMaintenance, l.Total, max));
            }

            StockSummary = L.Format("Workspace.Stock.Summary",
                lines.Count.ToString("N0", L.Culture),
                lines.Sum(l => l.InStore).ToString("N0", L.Culture),
                lines.Sum(l => l.OutOnDuty).ToString("N0", L.Culture),
                lines.Sum(l => l.AwayForMaintenance).ToString("N0", L.Culture));
            StockAvailable = true;
        }
        catch (ApiException)
        {
            StockAvailable = false;
        }
    }

    private async Task LoadRecentAsync(CancellationToken ct)
    {
        try
        {
            var page = await Api.DocumentsAsync(new ListQuery(Take: 8, Sort: "createdAt", Desc: true, UnitId: UnitId), ct);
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
