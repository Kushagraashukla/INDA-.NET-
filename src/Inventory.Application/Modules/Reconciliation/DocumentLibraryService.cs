using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Approvals;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Reconciliation;

namespace Inventory.Application.Modules.Reconciliation;

/// <summary>
/// Controlled document library and SOP revision (Kote SOP §22, W-22). A new document or a revision is proposed as a new version and becomes
/// current only through the approval chain (<c>REC.SOP_REVISION</c>, never decided by the proposer). On approval the earlier version is
/// superseded, not deleted, so the history of what applied when is always available.
/// </summary>
public sealed class DocumentLibraryService(
    IReconciliationData data,
    IAccessControl access,
    ApprovalService approvals,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    public Task<Guid> ProposeAsync(
        Guid unitId, string documentCode, string title, string categoryCode, string summary, DateTime issuedOn, DateTime? reviewDueOn, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await access.DemandAsync(PermissionCatalog.SettingsManage, unitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var code = Guard.Required(documentCode, "Document code").ToUpperInvariant();
                Guard.Rule(ControlledDocumentCategories.All.Contains(categoryCode), "lib.category", "Choose SOP, order, annexure or other.");
                Guard.Rule(reviewDueOn is null || reviewDueOn >= issuedOn, "lib.review", "The review date cannot be before the issue date.");
                var versions = await data.GetControlledVersionsAsync(code, ct).ConfigureAwait(false);
                Guard.Rule(versions.All(v => v.StatusCode != ControlledDocumentStatuses.AwaitingApproval), "lib.pending", "A revision of this document is already awaiting approval.");
                var document = new ControlledDocument
                {
                    DocumentCode = code,
                    VersionNo = (versions.FirstOrDefault()?.VersionNo ?? 0) + 1,
                    Title = Guard.Required(title, "Title"),
                    CategoryCode = categoryCode,
                    Summary = Guard.Required(summary, "Summary of the change"),
                    IssuedOn = issuedOn.ToUniversalTime(),
                    ReviewDueOn = reviewDueOn?.ToUniversalTime(),
                    SupersedesId = versions.FirstOrDefault(v => v.StatusCode == ControlledDocumentStatuses.Current)?.Id,
                    UnitId = unitId,
                    ProposedByUserId = user,
                    ProposedAt = clock.UtcNow,
                };
                data.Add(document);
                var request = await approvals.SubmitAsync(
                    new ApprovalSubmission(ApprovalActions.SopRevision, ApprovalSubjects.ControlledDocument, document.Id, $"{document.DocumentCode} v{document.VersionNo}", unitId, user), ct).ConfigureAwait(false);
                Guard.Rule(request is not null, "lib.approval_required", "A document revision always needs an approval rule that requires approval.");
                document.ApprovalRequestId = request!.Id;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return document.Id;
            },
            cancellationToken);
}

/// <summary>Approved → CURRENT and the version it replaces → SUPERSEDED; rejected → REJECTED.</summary>
public sealed class SopRevisionApprovalHandler(IReconciliationData data) : IApprovalOutcomeHandler
{
    public string SubjectType => ApprovalSubjects.ControlledDocument;

    public async Task OnApprovedAsync(ApprovalRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var document = Guard.Found(await data.FindControlledDocumentAsync(request.SubjectId, cancellationToken).ConfigureAwait(false), "Document", request.SubjectId);
        if (document.SupersedesId is { } previousId && await data.FindControlledDocumentAsync(previousId, cancellationToken).ConfigureAwait(false) is { } previous)
        {
            previous.StatusCode = ControlledDocumentStatuses.Superseded;
        }

        document.StatusCode = ControlledDocumentStatuses.Current;
    }

    public async Task OnRejectedAsync(ApprovalRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var document = Guard.Found(await data.FindControlledDocumentAsync(request.SubjectId, cancellationToken).ConfigureAwait(false), "Document", request.SubjectId);
        document.StatusCode = ControlledDocumentStatuses.Rejected;
    }
}
