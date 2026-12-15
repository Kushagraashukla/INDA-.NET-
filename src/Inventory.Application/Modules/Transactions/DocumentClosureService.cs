using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Domain.Modules.Transactions;

namespace Inventory.Application.Modules.Transactions;

/// <summary>
/// Kote SOP register 24: a posted document is reconciled (physical against documentary) and then closed. Closure is refused while a
/// discrepancy raised from the document is unresolved, and the two dates are kept on a separate record because the document itself is frozen.
/// </summary>
public sealed class DocumentClosureService(
    ITransactionData data,
    IAccessControl access,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    public Task ReconcileAsync(Guid documentId, string? remarks, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var document = Guard.Found(await data.FindDocumentAsync(documentId, ct).ConfigureAwait(false), "Document", documentId);
                await access.DemandAsync(PermissionCatalog.ReconciliationRecord, document.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(document.StatusCode == DocumentStatuses.Posted, "trx.closure.posted", "Only a posted document can be reconciled.");
                Guard.Rule(await data.FindClosureAsync(documentId, ct).ConfigureAwait(false) is null, "trx.closure.reconciled", "The document is already reconciled.");
                data.Add(new DocumentClosure
                {
                    DocumentId = documentId,
                    ReconciledAt = clock.UtcNow,
                    ReconciledByUserId = user,
                    Remarks = Guard.Optional(remarks),
                });
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    public Task CloseAsync(Guid documentId, string? remarks, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var document = Guard.Found(await data.FindDocumentAsync(documentId, ct).ConfigureAwait(false), "Document", documentId);
                await access.DemandAsync(PermissionCatalog.ReconciliationRecord, document.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var closure = Guard.Found(await data.FindClosureAsync(documentId, ct).ConfigureAwait(false), "Reconciliation of the document", documentId);
                Guard.Rule(closure.ClosedAt is null, "trx.closure.closed", "The document is already closed.");
                Guard.Rule(!await data.IsUnderReviewAsync(documentId, ct).ConfigureAwait(false), "trx.closure.discrepancy", "A discrepancy raised from this document is still open; resolve it first.");
                closure.ClosedAt = clock.UtcNow;
                closure.ClosedByUserId = user;
                closure.Remarks = Guard.Optional(remarks) ?? closure.Remarks;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);
}
