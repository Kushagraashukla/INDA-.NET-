using Inventory.Application.Common.Errors;
using Inventory.Application.Modules.Maintenance;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Transactions;

namespace Inventory.Application.Modules.Transactions;

/// <summary>
/// W4.1 serviceability guard on the shared posting pipeline: a serialized item that is UNSERVICEABLE or UNDER_MAINTENANCE cannot be put
/// on a generic ISSUE, TRANSFER or OWNERSHIP_TRANSFER. Duty draw (<see cref="DutyDrawGuard"/>), permanent issue and the issue voucher keep
/// their own checks. Other kinds are deliberately untouched: RETURN, DUTY_IN, RECEIPT (incl. dispatch receipts), MAINTENANCE_OUT/IN,
/// reversals and adjustments, so a faulty item can still come back, be repaired and be received. Lot and quantity-only lines are not
/// affected. It reads serviceability only; it never changes it, and adds no schema, code or permission.
/// </summary>
public sealed class ServiceabilityPostingGuard(Inventory.IInventoryData inventory, IRepairOutwardClearance clearance) : IPostingCheck
{
    private static readonly HashSet<string> GuardedKinds = [DocumentKinds.Issue, DocumentKinds.Transfer, DocumentKinds.OwnershipTransfer];

    public async Task CheckAsync(TransactionDocument document, IReadOnlyList<DocumentLine> lines, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(lines);
        if (!GuardedKinds.Contains(document.DocumentKindCode))
        {
            return;
        }

        foreach (var line in lines.Where(l => l.SerializedItemId is not null))
        {
            var serialId = line.SerializedItemId!.Value;
            if (document.DocumentKindCode == DocumentKinds.Transfer && await clearance.IsClearedAsync(serialId, cancellationToken).ConfigureAwait(false))
            {
                // W4: the repair demand is approved (or the item is at the workshop): the faulty item may travel by a W6 transfer.
                continue;
            }

            var item = Guard.Found(await inventory.FindSerializedItemAsync(serialId, cancellationToken).ConfigureAwait(false), "Serialized item", serialId);
            Guard.Rule(
                item.ServiceabilityCode == Serviceabilities.Serviceable,
                "trx.item.not_serviceable",
                $"Line {line.LineNo}: serial {item.SerialNumber} is {item.ServiceabilityCode.ToLowerInvariant().Replace('_', ' ')} and cannot be moved by this document.");
        }
    }
}
