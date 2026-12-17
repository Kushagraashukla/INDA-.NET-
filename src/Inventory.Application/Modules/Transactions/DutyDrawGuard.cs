using Inventory.Application.Common.Errors;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Transactions;

namespace Inventory.Application.Modules.Transactions;

/// <summary>
/// W2 draw guard: a serialized item may be drawn on duty (DUTY_OUT) only if it is serviceable, is not
/// permanently assigned to a person or team (W1), and is not reserved for a permanent-issue demand.
/// Items already out on duty, under maintenance or unserviceable are refused with a specific reason.
/// Lot and quantity-only lines are unaffected. This adds no schema and changes no permission.
/// </summary>
public sealed class DutyDrawGuard(
    Inventory.IInventoryData inventory,
    ITransactionData transactions,
    IPermanentIssueControls permanentIssue) : IPostingCheck
{
    public async Task CheckAsync(TransactionDocument document, IReadOnlyList<DocumentLine> lines, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(lines);
        if (document.DocumentKindCode != DocumentKinds.DutyOut)
        {
            return;
        }

        foreach (var line in lines.Where(l => l.SerializedItemId is not null))
        {
            var serialId = line.SerializedItemId!.Value;
            var item = Guard.Found(await inventory.FindSerializedItemAsync(serialId, cancellationToken).ConfigureAwait(false), "Serialized item", serialId);

            Guard.Rule(
                item.ServiceabilityCode == Serviceabilities.Serviceable,
                "trx.duty.not_serviceable",
                $"Line {line.LineNo}: serial {item.SerialNumber} is {item.ServiceabilityCode.ToLowerInvariant().Replace('_', ' ')} and cannot be drawn on duty.");

            var holdings = await transactions.FindHoldingsAsync(
                new HoldingQuery(line.ItemTypeId, serialId, null, document.FromStoreId, document.OwnerUnitId), cancellationToken).ConfigureAwait(false);
            Guard.Rule(
                holdings.All(h => h.AssignedPersonId is null && h.AssignedTeamId is null),
                "trx.duty.permanently_assigned",
                $"Line {line.LineNo}: serial {item.SerialNumber} is permanently assigned and cannot be drawn on duty.");

            Guard.Rule(
                !await permanentIssue.IsReservedForAnotherAsync(serialId, document.Id, cancellationToken).ConfigureAwait(false),
                "trx.duty.reserved",
                $"Line {line.LineNo}: serial {item.SerialNumber} is reserved for a permanent-issue demand and cannot be drawn on duty.");

        }
    }
}
