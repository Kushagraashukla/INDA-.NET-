using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Approvals;
using Inventory.Application.Modules.Inventory;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Reconciliation;

namespace Inventory.Application.Modules.Reconciliation;

/// <summary>
/// Loss and damage reporting (Kote SOP W-12). The report is made at once and can never be edited or deleted. An inquiry (board) is
/// ordered only through the approval chain (<c>REC.LOSS_INQUIRY</c>, the CO's order, never the reporter), and the report is closed
/// with written findings. Administrative accounting only; a report records what happened and does not determine guilt.
/// </summary>
public sealed class LossReportService(
    IReconciliationData data,
    IInventoryData inventory,
    IAccessControl access,
    ApprovalService approvals,
    IRecordNumbers numbers,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    public Task<Guid> ReportAsync(
        Guid unitId, Guid itemTypeId, Guid? serializedItemId, int quantity, string kindCode, DateTime discoveredAt, string circumstances, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await access.DemandAsync(PermissionCatalog.ReconciliationRecord, unitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(LossKinds.All.Contains(kindCode), "rec.loss.kind", "The report is a loss or a damage.");
                Guard.Rule(quantity > 0, "rec.loss.quantity", "Give the quantity lost or damaged.");
                Guard.Rule(discoveredAt.ToUniversalTime() <= clock.UtcNow, "rec.loss.future", "The time of discovery cannot be in the future.");
                _ = Guard.Found(await inventory.FindItemTypeAsync(itemTypeId, ct).ConfigureAwait(false), "Item type", itemTypeId);
                if (serializedItemId is { } serialId)
                {
                    var item = Guard.Found(await inventory.FindSerializedItemAsync(serialId, ct).ConfigureAwait(false), "Serialized item", serialId);
                    Guard.Rule(item.ItemTypeId == itemTypeId && quantity == 1, "rec.loss.item", "A serialized item is reported as one item of its own type.");
                }

                var now = clock.UtcNow;
                var report = new LossReport
                {
                    ReportNumber = await numbers.NextAsync(RecordSeries.LossReport, now.Year, ct).ConfigureAwait(false),
                    UnitId = unitId,
                    ItemTypeId = itemTypeId,
                    SerializedItemId = serializedItemId,
                    Quantity = quantity,
                    KindCode = kindCode,
                    DiscoveredAt = discoveredAt.ToUniversalTime(),
                    Circumstances = Guard.Required(circumstances, "Circumstances"),
                    ReportedAt = now,
                    ReportedByUserId = user,
                };
                data.Add(report);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return report.Id;
            },
            cancellationToken);

    /// <summary>Asks the approval chain for the order to hold an inquiry; the reporter cannot decide it.</summary>
    public Task<Guid> RequestInquiryAsync(Guid reportId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var report = Guard.Found(await data.FindLossReportAsync(reportId, ct).ConfigureAwait(false), "Loss report", reportId);
                await access.DemandAsync(PermissionCatalog.ReconciliationRecord, report.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(report.StatusCode == LossStatuses.Reported, "rec.loss.state", "An inquiry can be requested once, on a reported loss.");
                var request = await approvals.SubmitAsync(
                    new ApprovalSubmission(ApprovalActions.LossInquiry, ApprovalSubjects.LossReport, report.Id, report.ReportNumber, report.UnitId, user), ct).ConfigureAwait(false);
                Guard.Rule(request is not null, "rec.loss.approval_required", "An inquiry always needs an approval rule that requires approval.");
                report.InquiryRequestId = request!.Id;
                report.StatusCode = LossStatuses.OrderPending;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return request.Id;
            },
            cancellationToken);

    /// <summary>Closes the report with written findings after the inquiry was ordered.</summary>
    public Task CloseAsync(Guid reportId, string findings, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var report = Guard.Found(await data.FindLossReportAsync(reportId, ct).ConfigureAwait(false), "Loss report", reportId);
                await access.DemandAsync(PermissionCatalog.ReconciliationRecord, report.UnitId, ct).ConfigureAwait(false);
                Guard.Rule(report.StatusCode == LossStatuses.InquiryOrdered, "rec.loss.state", "Only a report with an ordered inquiry can be closed.");
                report.Findings = Guard.Required(findings, "Findings");
                report.ClosedAt = clock.UtcNow;
                report.StatusCode = LossStatuses.Closed;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);
}

/// <summary>Approved order → INQUIRY_ORDERED; rejected → back to REPORTED so the request can be made again with better grounds.</summary>
public sealed class LossInquiryApprovalHandler(IReconciliationData data, IClock clock) : IApprovalOutcomeHandler
{
    public string SubjectType => ApprovalSubjects.LossReport;

    public async Task OnApprovedAsync(ApprovalRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var report = Guard.Found(await data.FindLossReportAsync(request.SubjectId, cancellationToken).ConfigureAwait(false), "Loss report", request.SubjectId);
        report.StatusCode = LossStatuses.InquiryOrdered;
        report.InquiryOrderedAt = clock.UtcNow;
    }

    public async Task OnRejectedAsync(ApprovalRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var report = Guard.Found(await data.FindLossReportAsync(request.SubjectId, cancellationToken).ConfigureAwait(false), "Loss report", request.SubjectId);
        report.StatusCode = LossStatuses.Reported;
        report.InquiryRequestId = null;
    }
}
