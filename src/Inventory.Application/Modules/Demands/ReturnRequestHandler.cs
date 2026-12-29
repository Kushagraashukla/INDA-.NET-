using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Demands;
using Inventory.Domain.Modules.Transactions;

namespace Inventory.Application.Modules.Demands;

/// <summary>
/// Keeps the W3 lines in step with their RETURN voucher (events from Transactions, same transaction). Posting marks the lines POSTED;
/// a voucher cancelled outside W3 cancels its lines, which frees the issue lines, and a request left with nothing to return is cancelled
/// with the reason recorded. Both are safe to run twice.
/// </summary>
public sealed class ReturnRequestDocumentHandler(IReturnData data, ITransactionData transactions) : IDocumentEventHandler
{
    public async Task OnPostedAsync(TransactionDocument document, IReadOnlyList<DocumentLine> lines, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(lines);
        if (document.DocumentKindCode != DocumentKinds.Return)
        {
            return;
        }

        foreach (var line in await data.FindLinesByReturnDocumentLinesAsync([.. lines.Select(l => l.Id)], cancellationToken).ConfigureAwait(false))
        {
            if (line.LineStatusCode == ReturnLineStatuses.Received)
            {
                line.LineStatusCode = ReturnLineStatuses.Posted;
            }
        }
    }

    public async Task OnCancelledAsync(TransactionDocument document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.DocumentKindCode != DocumentKinds.Return)
        {
            return;
        }

        var documentLines = await transactions.GetLinesAsync(document.Id, cancellationToken).ConfigureAwait(false);
        var affected = await data.FindLinesByReturnDocumentLinesAsync([.. documentLines.Select(l => l.Id)], cancellationToken).ConfigureAwait(false);
        foreach (var requestId in affected.Select(l => l.RequestId).Distinct())
        {
            foreach (var line in affected.Where(l => l.RequestId == requestId && l.LineStatusCode == ReturnLineStatuses.Received))
            {
                line.LineStatusCode = ReturnLineStatuses.Cancelled;
            }

            var request = await data.FindRequestAsync(requestId, cancellationToken).ConfigureAwait(false);
            if (request is null || request.StatusCode is ReturnRequestStatuses.Closed or ReturnRequestStatuses.Cancelled)
            {
                continue;
            }

            var all = await data.FindLinesForUpdateAsync(requestId, cancellationToken).ConfigureAwait(false);
            if (!all.Any(l => l.LineStatusCode is ReturnLineStatuses.Received or ReturnLineStatuses.Posted or ReturnLineStatuses.Expected))
            {
                request.StatusCode = ReturnRequestStatuses.Cancelled;
                request.CancelReason = $"The return voucher {document.DocumentNumber} was cancelled.";
            }
        }
    }
}
