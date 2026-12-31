using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Inventory.Desktop.Api;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.ViewModels.Pages;

public sealed record ApprovalRow(ApprovalRequestListItem Request, string Action, string Requester, bool IsMine)
{
    public string Reference => Request.SubjectReference;

    public string Workflow => WorkflowNames.ForCode(Request.ActionCode);

    public string Status => Request.StatusCode;

    public DateTime SubmittedAt => Request.SubmittedAt;

    /// <summary>The W1 demand is marked urgent: the flag stays on its approval at every step.</summary>
    public bool IsUrgent => Request.IsUrgent;

    /// <summary>For a duty issue document: which indent, soldier and item it is for (so the approver knows what they are approving).</summary>
    public string? Summary { get; set; }

    public bool HasSummary => !string.IsNullOrEmpty(Summary);
}

public enum ApprovalTab
{
    Waiting,
    Decided,
}

/// <summary>
/// Approvals (maker–checker). The list shows requests of the working unit; the detail shows the
/// submitted record — requester, unit, items and quantities — and whether the signed-in user may
/// decide it (from the API's eligible-approver list). The maker can never decide their own request;
/// the API enforces this and the screen explains it instead of offering a button that would fail.
/// </summary>
public sealed partial class ApprovalsViewModel(PageContext context) : PageViewModel(context)
{
    public override string TitleKey => "Nav.Approvals";

    public override string GroupKey => "Nav.Group.Approvals";

    public override string? SubtitleKey => "Approvals.Subtitle";

    public ObservableCollection<ApprovalRow> Requests { get; } = [];

    public ObservableCollection<LineRow> SubjectLines { get; } = [];

    public ObservableCollection<ReviewFact> SubjectFacts { get; } = [];

    /// <summary>Approval steps of the selected request: who must decide, and any decisions already taken.</summary>
    public ObservableCollection<ApprovalStepView> Steps { get; } = [];

    [ObservableProperty]
    public partial ApprovalTab Tab { get; set; } = ApprovalTab.Waiting;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(CanDecide))]
    public partial ApprovalRow? Selected { get; set; }

    [ObservableProperty]
    public partial bool IsLoadingDetail { get; set; }

    /// <summary>True when the selected request names items (a document, or a duty indent): the items table is shown.</summary>
    [ObservableProperty]
    public partial bool HasSubjectLines { get; set; }

    /// <summary>Why the user may not decide (own request, not an eligible approver, already decided); null when they may.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDecide))]
    public partial string? DecisionBlockedReason { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDecide))]
    public partial bool EligibilityKnown { get; set; }

    [ObservableProperty]
    public partial int WaitingCount { get; set; }

    [ObservableProperty]
    public partial Guid? SubjectDocumentId { get; set; }

    /// <summary>The demand being decided, when the request is for a demand (opened on its own page).</summary>
    [ObservableProperty]
    public partial Guid? SubjectDemandId { get; set; }

    /// <summary>The soldier record being verified.</summary>
    [ObservableProperty]
    public partial Guid? SubjectPersonId { get; set; }

    /// <summary>The inspection being decided (opened with full lookup details).</summary>
    [ObservableProperty]
    public partial Guid? SubjectInspectionId { get; set; }

    public bool HasSelection => Selected is not null;

    public bool CanDecide => Selected is not null && EligibilityKnown && DecisionBlockedReason is null;

    /// <summary>The record the user opened from a task (its subject id); selected once the list loads.</summary>
    private Guid? _focusSubjectId;

    public override Task OnNavigatedToAsync(object? parameter, CancellationToken ct)
    {
        _focusSubjectId = parameter as Guid?;
        Tab = ApprovalTab.Waiting;
        return base.OnNavigatedToAsync(parameter, ct);
    }

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var rows = new List<ApprovalRow>();
        var statuses = Tab == ApprovalTab.Waiting ? new[] { "PENDING" } : ["APPROVED", "REJECTED"];
        // Stock documents (issue, return, receipt) are approved at the battalion, company work in the company:
        // look at the working unit and at the top unit above it (which includes every sub-unit), so nothing waits unseen.
        var top = Session.CurrentUnit;
        while (top?.ParentUnitId is { } parent && Session.Units.FirstOrDefault(u => u.Id == parent) is { } up)
        {
            top = up;
        }

        var scopes = new[] { UnitId, top?.Id ?? UnitId }.Distinct().ToList();
        foreach (var status in statuses)
        {
            var seen = new HashSet<Guid>();
            foreach (var scope in scopes)
            {
                try
                {
                    var page = await Api.ApprovalsAsync(new ListQuery(Take: 200, Sort: "submittedAt", Desc: Tab == ApprovalTab.Decided, UnitId: scope, Status: status), ct);
                    rows.AddRange(page.Items.Where(r => seen.Add(r.Id)).Select(r => new ApprovalRow(r, ActionText(r.ActionCode), Reference.UserLabel(r.MakerUserId, r.MakerName), r.MakerUserId == Session.UserId)));
                }
                catch (ApiException) when (scope != UnitId)
                {
                    // The wider view is a convenience; the working unit's own list is always shown.
                }
            }

            if (status == "PENDING")
            {
                WaitingCount = seen.Count;
            }
        }

        await AddDutySummariesAsync(rows, ct);

        Requests.Clear();
        var ordered = Tab == ApprovalTab.Waiting
            ? rows.OrderByDescending(r => r.SubmittedAt)                         // newest first
            : rows.OrderByDescending(r => r.Request.CompletedAt ?? r.SubmittedAt); // most recent decisions first
        foreach (var row in ordered)
        {
            Requests.Add(row);
        }

        var focus = _focusSubjectId;
        _focusSubjectId = null;
        Selected = (focus is { } id ? Requests.FirstOrDefault(r => r.Request.SubjectId == id) : null)
            ?? Requests.FirstOrDefault(r => !r.IsMine) ?? Requests.FirstOrDefault();
        return Requests.Count > 0;
    }

    private static string DutyLineText(DutyIssueLineView l) =>
        $"{l.IndentNumber} · {l.PersonName} — {l.ItemName}{(string.IsNullOrEmpty(l.SerialNumber) ? string.Empty : " (" + l.SerialNumber + ")")}";

    private async Task<List<DutyIssueLineView>> DutyLinesAsync(IEnumerable<Guid> scopes, CancellationToken ct)
    {
        var all = new List<DutyIssueLineView>();
        // Duty lines are kept per company, while the document is approved at the battalion: ask every unit at or below the document's unit.
        var units = Session.Units;
        bool IsUnder(Guid unit, Guid top)
        {
            for (var u = units.FirstOrDefault(x => x.Id == unit); u is not null; u = u.ParentUnitId is { } p ? units.FirstOrDefault(x => x.Id == p) : null)
            {
                if (u.Id == top)
                {
                    return true;
                }
            }

            return false;
        }

        var expanded = scopes.SelectMany(s => units.Where(u => IsUnder(u.Id, s)).Select(u => u.Id).Append(s)).Distinct().ToList();
        foreach (var scope in expanded)
        {
            try
            {
                all.AddRange(await Api.DutyIssueLinesAsync(scope, "PREPARED,VERIFIED,ISSUED,HANDED_OVER,RETURN_PREPARED,RETURNED", ct));
            }
            catch (ApiException)
            {
                // Only a convenience for the approver; the approval itself is still shown.
            }
        }

        return all;
    }

    /// <summary>Puts "who gets what" on every waiting request of these kinds, so the approver sees the items without opening it.</summary>
    private async Task AddDemandSummariesAsync(List<ApprovalRow> rows, CancellationToken ct)
    {
        foreach (var row in rows.Where(r => r.Request.StatusCode == "PENDING" && r.Request.ActionCode is "DMD.PERMANENT_ISSUE" or "DMD.DUTY_INDENT").Take(40))
        {
            try
            {
                if (row.Request.ActionCode == "DMD.PERMANENT_ISSUE")
                {
                    var pi = await Api.PermanentIssueAsync(row.Request.SubjectId, ct);
                    row.Summary = $"{pi.Item.ItemName} → {pi.Item.PersonName}";
                }
                else
                {
                    var lines = (await Api.DutyIndentAsync(row.Request.SubjectId, ct)).Lines.OrderBy(l => l.LineNo).ToList();
                    row.Summary = lines.Count == 0 ? null
                        : lines.Count == 1 ? $"{lines[0].ItemName} → {lines[0].PersonName}"
                        : $"{lines[0].ItemName} → {lines[0].PersonName} (+{lines.Count - 1})";
                }
            }
            catch (ApiException)
            {
                // Not readable by this approver: the row stays as it is.
            }
        }
    }

    private async Task AddDutySummariesAsync(List<ApprovalRow> rows, CancellationToken ct)
    {
        await AddDemandSummariesAsync(rows, ct);
        var duty = rows.Where(r => r.Request.ActionCode == "TRX.DUTY_OUT").ToList();
        if (duty.Count == 0)
        {
            return;
        }

        var lines = await DutyLinesAsync(duty.Select(r => r.Request.ScopeUnitId), ct);
        foreach (var row in duty)
        {
            var mine = lines.Where(l => l.IssueDocumentId == row.Request.SubjectId).DistinctBy(l => l.Id).Select(DutyLineText).ToList();
            row.Summary = mine.Count == 0 ? null : mine.Count == 1 ? mine[0] : $"{mine[0]} (+{mine.Count - 1})";
        }
    }

    private string ActionText(string actionCode)
    {
        // TRX.RECEIPT → Kind.RECEIPT; MNT.INSPECTION etc. → Action.MNT.INSPECTION
        var text = actionCode.StartsWith("TRX.", StringComparison.Ordinal) && actionCode != "TRX.PERIOD_REOPEN"
            ? L[$"Kind.{actionCode[4..]}"] : L[$"Action.{actionCode}"];
        return text.StartsWith('[') ? actionCode : text;
    }

    partial void OnTabChanged(ApprovalTab value) => _ = LoadSafelyAsync(CancellationToken.None);

    partial void OnSelectedChanged(ApprovalRow? value) => _ = LoadDetailAsync(value);

    private async Task LoadDetailAsync(ApprovalRow? row)
    {
        SubjectLines.Clear();
        HasSubjectLines = false;
        SubjectFacts.Clear();
        Steps.Clear();
        SubjectDocumentId = null;
        SubjectDemandId = null;
        SubjectPersonId = null;
        SubjectInspectionId = null;
        EligibilityKnown = false;
        DecisionBlockedReason = null;
        if (row is null)
        {
            return;
        }

        IsLoadingDetail = true;
        var r = row.Request;
        SubjectFacts.Add(new(L["Approvals.Field.Action"], row.Action));
        SubjectFacts.Add(new(L["Approvals.Field.Reference"], r.SubjectReference));
        SubjectFacts.Add(new(L["Approvals.Field.Requester"], row.Requester));
        SubjectFacts.Add(new(L["Document.Field.Unit"], Session.PathOf(r.ScopeUnitId)));
        SubjectFacts.Add(new(L["Approvals.Field.Submitted"], r.SubmittedAt.ToLocalTime().ToString("dd MMM yyyy, HHmm' Hrs'", L.Culture)));
        if (r.CompletedAt is { } done)
        {
            SubjectFacts.Add(new(L["Approvals.Field.Completed"], done.ToLocalTime().ToString("dd MMM yyyy, HHmm' Hrs'", L.Culture)));
        }

        try
        {
            if (r.SubjectType == "per_person")
            {
                SubjectPersonId = r.SubjectId;
            }

            if (r.SubjectType == "mnt_inspection")
            {
                SubjectInspectionId = r.SubjectId;
            }

            if (r.SubjectType == "dmd_demand")
            {
                SubjectDemandId = r.SubjectId;
            }

            if (r.SubjectType == "dmd_duty_indent")
            {
                var indent = await Api.DutyIndentAsync(r.SubjectId, CancellationToken.None);
                var i = indent.Item;
                SubjectFacts.Add(new(L["DutyIndent.Field.Activity"], L["DutyActivity." + i.ActivityTypeCode]));
                SubjectFacts.Add(new(L["DutyIndent.Field.Reference"], i.DutyReference));
                SubjectFacts.Add(new(L["Duty.Window"], new DutyIndentRow(i).Window));
                if (!string.IsNullOrWhiteSpace(indent.Remarks))
                {
                    SubjectFacts.Add(new(L["Workflow.Field.Remarks"], indent.Remarks));
                }

                foreach (var l in indent.Lines.OrderBy(l => l.LineNo))
                {
                    SubjectLines.Add(new LineRow(l.LineNo, l.ItemName, l.PersonnelNumber, l.RequestedQuantity, l.PersonName, l.ActivityDescription));
                }
            }

            if (r.ActionCode == "DMD.PERMANENT_ISSUE")
            {
                try
                {
                    var pi = await Api.PermanentIssueAsync(r.SubjectId, CancellationToken.None);
                    SubjectFacts.Add(new(L["Hav.Field.Soldier"], $"{pi.Item.PersonName} ({pi.Item.PersonnelNumber})"));
                    SubjectFacts.Add(new(L["Column.Item"], pi.Item.ItemName));
                    SubjectFacts.Add(new(L["Demand.Field.Purpose"], pi.Purpose));
                    SubjectFacts.Add(new(L["Hav.Field.Basis"], pi.EntitlementBasis));
                    SubjectFacts.Add(new(L["Hav.Entitlement"], L["Entitlement." + pi.Entitlement.StatusCode]));
                    var held = HeldOfTypeView.Of(pi);
                    SubjectFacts.Add(new(L["Demand.Section.PermanentIssue"], held.Text, held.Tone));
                    if (pi.RequiredBy is { } due)
                    {
                        SubjectFacts.Add(new(L["Hav.Field.RequiredBy"], due.ToString("dd MMM yyyy", L.Culture)));
                    }

                    if (!string.IsNullOrWhiteSpace(pi.Remarks))
                    {
                        SubjectFacts.Add(new(L["Workflow.Field.Remarks"], pi.Remarks));
                    }

                    if (!string.IsNullOrWhiteSpace(pi.Item.LastReason))
                    {
                        SubjectFacts.Add(new(L["Hav.Col.Reason"], pi.Item.LastReason));
                    }
                }
                catch (ApiException)
                {
                    // The approver may not be allowed to read the demand detail: the generic facts above remain.
                }
            }

            if (r.SubjectType == "trx_document")
            {
                var detail = await Api.DocumentAsync(r.SubjectId, CancellationToken.None);
                SubjectDocumentId = detail.Document.Id;
                var d = detail.Document;
                SubjectFacts.Add(new(L["Workflow.Field.When"], d.EffectiveAt.ToLocalTime().ToString("dd MMM yyyy, HHmm' Hrs'", L.Culture)));
                if (d.FromStoreId is not null)
                {
                    SubjectFacts.Add(new(L["Document.Field.From"], Reference.StoreName(d.FromStoreId)));
                }

                if (d.ToStoreId is not null)
                {
                    SubjectFacts.Add(new(L["Document.Field.To"], Reference.StoreName(d.ToStoreId)));
                }

                if (!string.IsNullOrWhiteSpace(detail.SourceReference))
                {
                    SubjectFacts.Add(new(L["Workflow.Field.Source"], detail.SourceReference));
                }

                if (!string.IsNullOrWhiteSpace(detail.Remarks))
                {
                    SubjectFacts.Add(new(L["Workflow.Field.Remarks"], detail.Remarks));
                }

                if (r.ActionCode == "TRX.DUTY_OUT")
                {
                    var dutyLines = (await DutyLinesAsync([r.ScopeUnitId], CancellationToken.None)).Where(l => l.IssueDocumentId == r.SubjectId).DistinctBy(l => l.Id).ToList();
                    if (dutyLines.Count > 0)
                    {
                        SubjectFacts.Insert(2, new(L["DutyIndent.Field.Indent"], string.Join(", ", dutyLines.Select(l => l.IndentNumber).Distinct())));
                        SubjectFacts.Insert(3, new(L["Hav.Field.Soldier"], string.Join(", ", dutyLines.Select(l => l.PersonName).Distinct())));
                        var n = 0;
                        foreach (var l in dutyLines)
                        {
                            SubjectLines.Add(new LineRow(++n, l.ItemName, l.SerialNumber ?? l.LotNumber ?? "—", l.Quantity, l.PersonName, l.VerifiedByName is { } v ? L.Format("DutyIndent.CounterCheckedBy", v) : null));
                        }

                        HasSubjectLines = true;
                        goto linesDone;
                    }
                }

                foreach (var l in detail.Lines.OrderBy(l => l.LineNo))
                {
                    var assigned = l.PersonId is { } p ? Reference.PersonName(p) : "—";
                    var identity = l.SerializedItemId is { } s ? ReferenceData.Short(s) : l.LotId is { } lot ? ReferenceData.Short(lot) : "—";
                    SubjectLines.Add(new LineRow(l.LineNo, Reference.ItemName(l.ItemTypeId), identity, l.Quantity, assigned, l.LineRemarks));
                }
            }

            linesDone:
            HasSubjectLines = SubjectLines.Count > 0;
            foreach (var step in (await Api.ApprovalRequestAsync(r.Id, CancellationToken.None)).Steps)
            {
                Steps.Add(step);
            }

            if (r.StatusCode != "PENDING")
            {
                DecisionBlockedReason = L["Approvals.Blocked.Decided"];
            }
            else if (row.IsMine)
            {
                DecisionBlockedReason = L["Approvals.Blocked.Own"];
            }
            else
            {
                // The API answers for the profile in force (a role held only under another profile does not count).
                var eligibility = await Api.EligibilityAsync(r.Id, CancellationToken.None);
                DecisionBlockedReason = eligibility.CanDecideNow ? null
                    : eligibility.Reason == "apr.distinct_approvers" ? L["Guide.You.Distinct"]
                    : L["Approvals.Blocked.NotEligible"];
            }

            EligibilityKnown = true;
        }
        catch (ApiException ex)
        {
            ActionMessage = UserMessage.From(ex, UnitName);
        }
        finally
        {
            IsLoadingDetail = false;
        }
    }

    [RelayCommand]
    private async Task ApproveAsync(CancellationToken ct)
    {
        if (Selected is not { } row || !CanDecide)
        {
            return;
        }

        var confirmed = await Dialogs.ConfirmAsync(new ConfirmRequest(
            L["Approvals.Approve.Title"],
            L.Format("Approvals.Approve.Message", row.Action, row.Reference),
            L["Approvals.Approve.Confirm"],
            [.. SubjectFacts.Select(f => new KeyValuePair<string, string>(f.Label, f.Value))],
            FactTones: SubjectFacts.Where(f => f.Tone is not null).ToDictionary(f => f.Label, f => f.Tone!),
            Consequence: L[row.Request.ActionCode == "DMD.PERMANENT_ISSUE" ? "Approvals.Approve.ConsequenceW1" : "Approvals.Approve.Consequence"]));
        if (!confirmed)
        {
            return;
        }

        var remarks = await Dialogs.PromptAsync(new PromptRequest(L["Approvals.Remarks.Title"], L["Approvals.Remarks.Message"], L["Approvals.Remarks.Label"], L["Approvals.Approve.Confirm"], Required: false));
        if (remarks is null)
        {
            return;
        }

        await DecideAsync(row, approve: true, remarks.Length == 0 ? null : remarks, ct);
    }

    [RelayCommand]
    private async Task RejectAsync(CancellationToken ct)
    {
        if (Selected is not { } row || !CanDecide)
        {
            return;
        }

        var reason = await Dialogs.PromptAsync(new PromptRequest(L["Approvals.Reject.Title"], L.Format("Approvals.Reject.Message", row.Action, row.Reference),
            L["Approvals.Reject.Reason"], L["Approvals.Reject.Confirm"], Required: true, IsDestructive: true));
        if (reason is null)
        {
            return;
        }

        await DecideAsync(row, approve: false, reason, ct);
    }

    /// <summary>Sends the subject back to its maker for correction (a reason is required); the history is kept.</summary>
    [RelayCommand]
    private async Task ReturnForCorrectionAsync(CancellationToken ct)
    {
        if (Selected is not { } row || !CanDecide)
        {
            return;
        }

        var reason = await Dialogs.PromptAsync(new PromptRequest(L["Demand.Return.Title"], L.Format("Approvals.Return.Message", row.Action, row.Reference),
            L["Common.Reason"], L["Demand.Return.Confirm"], Required: true));
        if (reason is null)
        {
            return;
        }

        string? outcome = null;
        if (await RunActionAsync(async () => outcome = (await Api.DecideAsync(row.Request.Id, "RETURNED", reason, ct, $"decide:{row.Request.Id:N}:returned")).Status))
        {
            var text = L.Format("Approvals.Done.Returned", row.Reference);
            Announce(UserMessage.Success(text, L["Approvals.Done.Rejected.Detail"]), text, row.Reference);
            await LoadSafelyAsync(ct);
        }
    }

    private async Task DecideAsync(ApprovalRow row, bool approve, string? remarks, CancellationToken ct)
    {
        string? outcome = null;
        if (await RunActionAsync(async () => outcome = (await Api.DecideAsync(row.Request.Id, approve, remarks, ct, $"decide:{row.Request.Id:N}:{approve}")).Status))
        {
            var key = approve ? (outcome == "APPROVED" ? "Approvals.Done.Approved" : "Approvals.Done.StepApproved") : "Approvals.Done.Rejected";
            var text = L.Format(key, row.Reference);
            Announce(UserMessage.Success(text, approve ? L["Approvals.Done.Approved.Detail"] : L["Approvals.Done.Rejected.Detail"]), text, row.Reference);
            await LoadSafelyAsync(ct);
        }
    }

    [RelayCommand]
    private Task OpenSubjectAsync() => SubjectDocumentId is { } id ? NavigateAsync(PageKey.DocumentDetail, id)
        : SubjectDemandId is { } demand ? NavigateAsync(PageKey.Demand, demand)
        : SubjectInspectionId is { } inspection ? NavigateAsync(PageKey.Inspection, inspection)
        : SubjectPersonId is { } person ? NavigateAsync(PageKey.Person, person) : Task.CompletedTask;
}
