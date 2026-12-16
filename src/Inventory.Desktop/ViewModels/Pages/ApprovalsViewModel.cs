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

    public string Status => Request.StatusCode;

    public DateTime SubmittedAt => Request.SubmittedAt;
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

    public bool HasSelection => Selected is not null;

    public bool CanDecide => Selected is not null && EligibilityKnown && DecisionBlockedReason is null;

    protected override async Task<bool> LoadAsync(CancellationToken ct)
    {
        var rows = new List<ApprovalRow>();
        var statuses = Tab == ApprovalTab.Waiting ? new[] { "PENDING" } : ["APPROVED", "REJECTED"];
        foreach (var status in statuses)
        {
            var page = await Api.ApprovalsAsync(new ListQuery(Take: 200, Sort: "submittedAt", Desc: Tab == ApprovalTab.Decided, UnitId: UnitId, Status: status), ct);
            rows.AddRange(page.Items.Select(r => new ApprovalRow(r, ActionText(r.ActionCode), Reference.UserLabel(r.MakerUserId, r.MakerName), r.MakerUserId == Session.UserId)));
            if (status == "PENDING")
            {
                WaitingCount = page.Total;
            }
        }

        Requests.Clear();
        var ordered = Tab == ApprovalTab.Waiting
            ? rows.OrderBy(r => r.SubmittedAt)                                   // oldest first: first come, first decided
            : rows.OrderByDescending(r => r.Request.CompletedAt ?? r.SubmittedAt); // most recent decisions first
        foreach (var row in ordered)
        {
            Requests.Add(row);
        }

        Selected = Requests.FirstOrDefault(r => !r.IsMine) ?? Requests.FirstOrDefault();
        return Requests.Count > 0;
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
        SubjectFacts.Clear();
        Steps.Clear();
        SubjectDocumentId = null;
        SubjectDemandId = null;
        SubjectPersonId = null;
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

            if (r.SubjectType == "dmd_demand")
            {
                SubjectDemandId = r.SubjectId;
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

                foreach (var l in detail.Lines.OrderBy(l => l.LineNo))
                {
                    var assigned = l.PersonId is { } p ? Reference.PersonName(p) : "—";
                    var identity = l.SerializedItemId is { } s ? ReferenceData.Short(s) : l.LotId is { } lot ? ReferenceData.Short(lot) : "—";
                    SubjectLines.Add(new LineRow(l.LineNo, Reference.ItemName(l.ItemTypeId), identity, l.Quantity, assigned, l.LineRemarks));
                }
            }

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
        : SubjectPersonId is { } person ? NavigateAsync(PageKey.Person, person) : Task.CompletedTask;
}
