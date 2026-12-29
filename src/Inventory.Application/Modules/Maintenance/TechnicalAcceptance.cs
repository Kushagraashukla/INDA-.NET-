using Inventory.Application.Common.Errors;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Transactions;

namespace Inventory.Application.Modules.Maintenance;

/// <summary>Read port for technical acceptance (approved acceptance inspections and dispatch receipts).</summary>
public interface IAcceptanceData
{
    Task<Guid?> FindInspectionTypeIdAsync(string typeCode, CancellationToken cancellationToken);

    /// <summary>Effective time of the latest posted receipt against a dispatch that took in the serial or lot, if any.</summary>
    Task<DateTime?> LastDispatchReceiptAtAsync(Guid? serializedItemId, Guid? lotId, CancellationToken cancellationToken);

    /// <summary>Whether an APPROVED inspection of the type found the serial or lot SATISFACTORY at or after <paramref name="since"/>.</summary>
    Task<bool> IsAcceptedSinceAsync(Guid inspectionTypeId, Guid? serializedItemId, Guid? lotId, DateTime since, CancellationToken cancellationToken);

    /// <summary>Whether a posted, unreversed receipt against a dispatch took the item type into the store.</summary>
    Task<bool> HasDispatchReceiptIntoStoreAsync(Guid itemTypeId, Guid storeId, CancellationToken cancellationToken);
}

/// <summary>
/// Values of <c>TECHNICAL_ACCEPTANCE_QUANTITY_POLICY</c> for quantity-only items (no serial, no lot), which
/// cannot be named on an inspection record. Unset or unknown counts as <see cref="Unresolved"/>: onward
/// movement of such items received against a dispatch is blocked until an administrator decides.
/// Pending unit confirmation; a per-quantity acceptance record would need an approved schema change.
/// </summary>
public static class QuantityAcceptancePolicies
{
    public const string Unresolved = "UNRESOLVED";
    public const string NotApplicable = "NOT_APPLICABLE";
}

/// <summary>A serial or lot received against a dispatch that still awaits technical acceptance.</summary>
public sealed record PendingAcceptance(int LineNo, Guid ItemTypeId, Guid? SerializedItemId, Guid? LotId);

/// <summary>
/// Technical-acceptance gate (setting <c>TECHNICAL_ACCEPTANCE_REQUIRED</c>, fail-safe seed on).
/// Serialized items and lots taken in by a receipt against a dispatch may not move onward (issue,
/// transfer, duty out, ownership transfer) until an APPROVED inspection of the configured acceptance
/// type (<c>TECHNICAL_ACCEPTANCE_INSPECTION_TYPE</c>) found them SATISFACTORY after that receipt.
/// Recording an inspection never makes an item acceptable by itself: its approval does.
/// Quantity-only items (no serial, no lot) cannot be named on an inspection and are not gated.
/// </summary>
public sealed class TechnicalAcceptanceGate(IAcceptanceData data, ITransactionData transactions, IAdministrationReader administration, IRepairOutwardClearance repairs) : IPostingCheck
{
    private static readonly HashSet<string> OnwardKinds =
        [DocumentKinds.Issue, DocumentKinds.Transfer, DocumentKinds.DutyOut, DocumentKinds.OwnershipTransfer];

    public async Task CheckAsync(TransactionDocument document, IReadOnlyList<DocumentLine> lines, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(lines);
        if (!OnwardKinds.Contains(document.DocumentKindCode)
            || !await administration.GetBooleanAsync(SettingKeys.TechnicalAcceptanceRequired, SettingKeys.TechnicalAcceptanceRequiredSeed, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        var pending = await PendingAsync(lines, cancellationToken).ConfigureAwait(false);
        if (pending.Count > 0)
        {
            throw new BusinessRuleException(
                "mnt.acceptance.pending",
                $"Line {pending[0].LineNo}: technical acceptance of the received item is pending; it cannot move onward until an approved acceptance inspection records it as satisfactory.");
        }

        if (document.FromStoreId is { } storeId && !await QuantityPolicyResolvedAsync(cancellationToken).ConfigureAwait(false))
        {
            foreach (var line in lines.Where(l => l.SerializedItemId is null && l.LotId is null))
            {
                if (await data.HasDispatchReceiptIntoStoreAsync(line.ItemTypeId, storeId, cancellationToken).ConfigureAwait(false))
                {
                    throw new BusinessRuleException(
                        "mnt.acceptance.quantity_policy",
                        $"Line {line.LineNo}: this item arrived in the store against a dispatch, and no acceptance policy is configured for quantity-only items. An administrator must set {SettingKeys.TechnicalAcceptanceQuantityPolicy} (pending unit confirmation) before it can move onward.");
                }
            }
        }
    }

    private async Task<bool> QuantityPolicyResolvedAsync(CancellationToken cancellationToken) =>
        string.Equals(
            await administration.GetTextAsync(SettingKeys.TechnicalAcceptanceQuantityPolicy, QuantityAcceptancePolicies.Unresolved, cancellationToken).ConfigureAwait(false),
            QuantityAcceptancePolicies.NotApplicable,
            StringComparison.OrdinalIgnoreCase);

    /// <summary>Items of a posted receipt against a dispatch that still await technical acceptance (empty when the gate is off).</summary>
    public async Task<IReadOnlyList<PendingAcceptance>> PendingForReceiptAsync(Guid receiptDocumentId, CancellationToken cancellationToken)
    {
        if (!await administration.GetBooleanAsync(SettingKeys.TechnicalAcceptanceRequired, SettingKeys.TechnicalAcceptanceRequiredSeed, cancellationToken).ConfigureAwait(false))
        {
            return [];
        }

        var document = await transactions.FindDocumentAsync(receiptDocumentId, cancellationToken).ConfigureAwait(false);
        if (document is not { DispatchDocumentId: not null, StatusCode: DocumentStatuses.Posted })
        {
            return [];
        }

        var lines = await transactions.GetLinesAsync(receiptDocumentId, cancellationToken).ConfigureAwait(false);
        var pending = await PendingAsync(lines, cancellationToken).ConfigureAwait(false);
        if (!await QuantityPolicyResolvedAsync(cancellationToken).ConfigureAwait(false))
        {
            pending.AddRange(lines.Where(l => l.SerializedItemId is null && l.LotId is null).Select(l => new PendingAcceptance(l.LineNo, l.ItemTypeId, null, null)));
        }

        return pending;
    }

    private async Task<List<PendingAcceptance>> PendingAsync(IReadOnlyList<DocumentLine> lines, CancellationToken cancellationToken)
    {
        var pending = new List<PendingAcceptance>();
        Guid? typeId = null;
        var typeResolved = false;
        foreach (var line in lines.Where(l => l.SerializedItemId is not null || l.LotId is not null))
        {
            var receivedAt = await data.LastDispatchReceiptAtAsync(line.SerializedItemId, line.LotId, cancellationToken).ConfigureAwait(false);
            if (receivedAt is null)
            {
                continue;
            }

            // W4: an item the Armourer accepted after repair has its technical acceptance; one in a repair flow that is cleared for the workshop is going back, not onward.
            if (line.SerializedItemId is { } serial
                && (await repairs.IsClearedAsync(serial, cancellationToken).ConfigureAwait(false) || await repairs.IsAcceptedSinceAsync(serial, receivedAt.Value, cancellationToken).ConfigureAwait(false)))
            {
                continue;
            }

            if (!typeResolved)
            {
                var code = await administration.GetTextAsync(SettingKeys.TechnicalAcceptanceInspectionType, string.Empty, cancellationToken).ConfigureAwait(false);
                typeId = code.Length == 0 ? null : await data.FindInspectionTypeIdAsync(code, cancellationToken).ConfigureAwait(false);
                typeResolved = true;
            }

            // Not configured: nothing can count as acceptance, so the item stays blocked (fail-safe).
            if (typeId is null || !await data.IsAcceptedSinceAsync(typeId.Value, line.SerializedItemId, line.LotId, receivedAt.Value, cancellationToken).ConfigureAwait(false))
            {
                pending.Add(new PendingAcceptance(line.LineNo, line.ItemTypeId, line.SerializedItemId, line.LotId));
            }
        }

        return pending;
    }
}
