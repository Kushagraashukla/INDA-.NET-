using Inventory.Application.Common.Errors;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Transactions;

namespace Inventory.Application.Modules.Transactions;

/// <summary>
/// W4.2 Phase 0 (TD-07): a REVERSAL of a posted RETURN or DUTY_IN is refused while any serialized item of the original document is
/// UNSERVICEABLE or UNDER_MAINTENANCE. Reversing such a document would put the item back on the soldier or back out on duty without
/// going through any serviceability check. The guard runs on the shared posting pipeline (validation and posting), so it refuses before
/// any ledger, holding or assignment write. It reads serviceability only; it changes nothing. Lot and quantity-only lines, and reversals
/// of any other document kind, are not affected. It has no open-repair-flow logic. If the original document cannot be read, the reversal
/// is refused rather than let through.
/// </summary>
public sealed class ReversalServiceabilityGuard(ITransactionData transactions, Inventory.IInventoryData inventory) : IPostingCheck
{
    public const string ErrorCode = "trx.reversal.item_not_serviceable";

    private static readonly HashSet<string> GuardedOriginals = [DocumentKinds.Return, DocumentKinds.DutyIn];

    public async Task CheckAsync(TransactionDocument document, IReadOnlyList<DocumentLine> lines, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(lines);
        if (document.DocumentKindCode != DocumentKinds.Reversal)
        {
            return;
        }

        // Fail safe: a reversal that does not name a readable original cannot be shown to be harmless.
        var originalId = document.ReversesDocumentId;
        Guard.Rule(originalId is not null, "trx.reversal.original_missing", "The reversal does not name the document it reverses.");
        var original = Guard.Found(await transactions.FindDocumentAsync(originalId!.Value, cancellationToken).ConfigureAwait(false), "Document", originalId.Value);
        if (!GuardedOriginals.Contains(original.DocumentKindCode))
        {
            return;
        }

        foreach (var line in await transactions.GetLinesAsync(original.Id, cancellationToken).ConfigureAwait(false))
        {
            if (line.SerializedItemId is not { } serialId)
            {
                continue;
            }

            var item = Guard.Found(await inventory.FindSerializedItemAsync(serialId, cancellationToken).ConfigureAwait(false), "Serialized item", serialId);
            Guard.Rule(
                item.ServiceabilityCode == Serviceabilities.Serviceable,
                ErrorCode,
                $"Line {line.LineNo}: serial {item.SerialNumber} is {item.ServiceabilityCode.ToLowerInvariant().Replace('_', ' ')}, so the {original.DocumentKindCode.ToLowerInvariant().Replace('_', ' ')} cannot be reversed.");
        }
    }
}
