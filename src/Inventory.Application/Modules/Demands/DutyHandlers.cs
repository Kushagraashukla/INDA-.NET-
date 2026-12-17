using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Modules.Approvals;
using Inventory.Application.Modules.Inventory;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Demands;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Transactions;

namespace Inventory.Application.Modules.Demands;

/// <summary>
/// The end of a duty-indent request. Approval makes the indent APPROVED with the approved quantities and issues nothing; a rejection
/// ends it, and a return sends it back to the Company Havildar with the approver's reason.
/// </summary>
public sealed class DutyIndentApprovalHandler(IDutyData data, IApprovalData approvalData) : IApprovalOutcomeHandler
{
    public string SubjectType => ApprovalSubjects.DutyIndent;

    public async Task OnApprovedAsync(ApprovalRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (indent, last) = await LoadAsync(request, cancellationToken).ConfigureAwait(false);
        indent.StatusCode = DutyIndentStatuses.Approved;
        indent.DecisionByUserId = last?.DecidedByUserId;
        indent.DecisionAt = last?.DecidedAt;
        indent.DecisionReason = last?.Remarks;
        foreach (var line in await data.GetIndentLinesAsync(indent.Id, cancellationToken).ConfigureAwait(false))
        {
            line.ApprovedQuantity = line.RequestedQuantity;
        }
    }

    public Task OnRejectedAsync(ApprovalRequest request, CancellationToken cancellationToken) => EndAsync(request, DutyIndentStatuses.Rejected, cancellationToken);

    public Task OnReturnedAsync(ApprovalRequest request, CancellationToken cancellationToken) => EndAsync(request, DutyIndentStatuses.Returned, cancellationToken);

    private async Task EndAsync(ApprovalRequest request, string status, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (indent, last) = await LoadAsync(request, cancellationToken).ConfigureAwait(false);
        indent.StatusCode = status;
        indent.DecisionByUserId = last?.DecidedByUserId;
        indent.DecisionAt = last?.DecidedAt;
        indent.DecisionReason = last?.Remarks;
    }

    private async Task<(DutyIndent Indent, ApprovalRequestStep? Last)> LoadAsync(ApprovalRequest request, CancellationToken cancellationToken)
    {
        var indent = Guard.Found(await data.FindIndentAsync(request.SubjectId, cancellationToken).ConfigureAwait(false), "Duty indent", request.SubjectId);
        Guard.Rule(indent.StatusCode == DutyIndentStatuses.Raised && indent.ApprovalRequestId == request.Id, "duty.indent.state", "The indent is not waiting for this request.");
        var steps = await approvalData.GetRequestStepsTrackedAsync(request.Id, cancellationToken).ConfigureAwait(false);
        return (indent, steps.Where(s => s.DecisionCode is not null).MaxBy(s => s.StepNo));
    }
}

/// <summary>
/// Follows the posting of the duty documents. A posted <c>DUTY_OUT</c> marks its issue line ISSUED (the item is out on duty). A posted
/// <c>DUTY_IN</c> accounts the returned quantity and closes the line when everything is back; a return reported damaged leaves the
/// item UNSERVICEABLE, so it can only become serviceable again through a maintenance case, never because it was handed back.
/// </summary>
public sealed class DutyDocumentHandler(IDutyData data, IInventoryData inventory, IClock clock) : IDocumentEventHandler
{
    public async Task OnPostedAsync(TransactionDocument document, IReadOnlyList<DocumentLine> lines, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.DocumentKindCode == DocumentKinds.DutyOut)
        {
            if (await data.FindIssueLineByIssueDocumentAsync(document.Id, cancellationToken).ConfigureAwait(false) is { } issue)
            {
                issue.StatusCode = DutyIssueStatuses.Issued;
                issue.IssuedAt = clock.UtcNow;
                await IssuedAsync(issue, cancellationToken).ConfigureAwait(false);
            }

            return;
        }

        if (document.DocumentKindCode != DocumentKinds.DutyIn
            || await data.FindIssueLineByReturnDocumentAsync(document.Id, cancellationToken).ConfigureAwait(false) is not { } line)
        {
            return;
        }

        line.ReturnedQuantity += line.ReturnQuantity ?? 0;
        var fully = line.ReturnedQuantity >= line.Quantity;
        line.StatusCode = fully ? DutyIssueStatuses.Returned : (await data.GetHandoversAsync(line.Id, cancellationToken).ConfigureAwait(false)).Count > 0 ? DutyIssueStatuses.HandedOver : DutyIssueStatuses.Issued;
        if (line.ReturnConditionCode == "DEFECT_REPORTED" && line.SerializedItemId is { } serialId
            && await inventory.FindSerializedItemAsync(serialId, cancellationToken).ConfigureAwait(false) is { } item
            && item.ServiceabilityCode == Serviceabilities.Serviceable)
        {
            item.ServiceabilityCode = Serviceabilities.Unserviceable;
        }

        if (fully)
        {
            await CompleteIndentAsync(line, cancellationToken).ConfigureAwait(false);
        }
    }

    public Task OnCancelledAsync(TransactionDocument document, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>
    /// The second-person approver refused a controlled duty movement (nothing was posted). The line goes back exactly as it does when the
    /// Kote JCO refuses it: a refused issue becomes REJECTED (the serial is free again); a refused return restores the custody the line
    /// had before the return (ISSUED, or HANDED_OVER when a handover is on record) and forgets the unposted return. The approver, time and
    /// reason stay in the approval history; the reason is copied onto the line for the desks. Calling it twice changes nothing: it acts
    /// only on a line still waiting for this very document.
    /// </summary>
    public async Task OnRejectedAsync(TransactionDocument document, string? reason, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.StatusCode != DocumentStatuses.Rejected)
        {
            return;
        }

        var why = string.IsNullOrWhiteSpace(reason) ? "no reason given" : reason.Trim();
        if (document.DocumentKindCode == DocumentKinds.DutyOut)
        {
            if (await data.FindIssueLineByIssueDocumentAsync(document.Id, cancellationToken).ConfigureAwait(false) is { StatusCode: DutyIssueStatuses.Verified } issue)
            {
                issue.StatusCode = DutyIssueStatuses.Rejected;
                issue.RejectReason = $"Not approved by the second person: {why}";
            }

            return;
        }

        if (document.DocumentKindCode == DocumentKinds.DutyIn
            && await data.FindIssueLineByReturnDocumentAsync(document.Id, cancellationToken).ConfigureAwait(false) is { StatusCode: DutyIssueStatuses.ReturnPrepared } line)
        {
            line.StatusCode = (await data.GetHandoversAsync(line.Id, cancellationToken).ConfigureAwait(false)).Count > 0 ? DutyIssueStatuses.HandedOver : DutyIssueStatuses.Issued;
            line.ConditionRemarks = $"Return not approved by the second person: {why}";
            DutyService.ClearReturn(line);
        }
    }

    private async Task IssuedAsync(DutyIssueLine issue, CancellationToken ct)
    {
        var indentLine = await data.FindIndentLineAsync(issue.IndentLineId, ct).ConfigureAwait(false);
        if (indentLine is null)
        {
            return;
        }

        var sum = (await data.GetIssueLinesAsync(issue.IndentId, ct).ConfigureAwait(false))
            .Where(l => l.IndentLineId == indentLine.Id && l.StatusCode is DutyIssueStatuses.Issued or DutyIssueStatuses.HandedOver or DutyIssueStatuses.ReturnPrepared or DutyIssueStatuses.Returned)
            .Sum(l => l.Quantity);
        if (sum >= (indentLine.ApprovedQuantity ?? indentLine.RequestedQuantity))
        {
            indentLine.StatusCode = DutyIndentLineStatuses.Fulfilled;
        }
    }

    /// <summary>The indent is COMPLETED when every line is fulfilled or cancelled and everything issued is back.</summary>
    private async Task CompleteIndentAsync(DutyIssueLine line, CancellationToken ct)
    {
        var indent = await data.FindIndentAsync(line.IndentId, ct).ConfigureAwait(false);
        if (indent is null || indent.StatusCode != DutyIndentStatuses.Approved)
        {
            return;
        }

        var lines = await data.GetIndentLinesAsync(indent.Id, ct).ConfigureAwait(false);
        var issued = await data.GetIssueLinesAsync(indent.Id, ct).ConfigureAwait(false);
        if (lines.All(l => l.StatusCode != DutyIndentLineStatuses.Open) && issued.All(i => i.StatusCode is DutyIssueStatuses.Returned or DutyIssueStatuses.Rejected or DutyIssueStatuses.Cancelled))
        {
            indent.StatusCode = DutyIndentStatuses.Completed;
        }
    }
}
