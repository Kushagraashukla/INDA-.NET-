using Inventory.Application.Common.Errors;
using Inventory.Domain.Modules.Demands;

namespace Inventory.Application.Modules.Demands;

/// <summary>Pure rules of the W6 transfer workflow: the allowed moves of a request and the maker-checker separations.</summary>
public static class TransferRules
{
    private static readonly Dictionary<string, string[]> Moves = new()
    {
        [TransferRequestStatuses.Raised] = [TransferRequestStatuses.Approved, TransferRequestStatuses.Rejected, TransferRequestStatuses.Cancelled],
        [TransferRequestStatuses.Approved] = [TransferRequestStatuses.Prepared, TransferRequestStatuses.Cancelled],
        [TransferRequestStatuses.Prepared] = [TransferRequestStatuses.Verified, TransferRequestStatuses.Cancelled],
        [TransferRequestStatuses.Verified] = [TransferRequestStatuses.InTransit, TransferRequestStatuses.Cancelled],
        [TransferRequestStatuses.InTransit] = [TransferRequestStatuses.Transferred, TransferRequestStatuses.ReturnedToKote, TransferRequestStatuses.LostInTransit],
        [TransferRequestStatuses.Transferred] = [TransferRequestStatuses.Closed],
        [TransferRequestStatuses.ReturnedToKote] = [TransferRequestStatuses.Closed],
    };

    public static bool CanMove(string from, string to) => Moves.TryGetValue(from, out var next) && next.Contains(to);

    public static void RequireMove(string from, string to) =>
        Guard.Rule(CanMove(from, to), "trf.status.move", $"A transfer request that is {from} cannot become {to}.");

    /// <summary>The CO who approves is never the Quartermaster who raised the request.</summary>
    public static void RequireApproverIsNotRaiser(Guid approver, Guid raiser) =>
        Guard.Rule(approver != raiser, "trf.approve.maker_checker", "The request must be approved by someone other than the person who raised it.");

    /// <summary>The Kote JCO who verifies the voucher is never the Kote NCO who prepared it.</summary>
    public static void RequireVerifierIsNotPreparer(Guid verifier, Guid? preparer) =>
        Guard.Rule(preparer is null || verifier != preparer, "trf.verify.maker_checker", "The voucher must be verified by someone other than the person who prepared it.");

    public static void ValidateNew(Guid fromStoreId, Guid toStoreId, string? authority, string? carrier, bool temporary, DateOnly? returnOn, DateOnly today, int lineCount)
    {
        Guard.Rule(fromStoreId != Guid.Empty && toStoreId != Guid.Empty, "trf.request.stores", "Choose the sending and the receiving store.");
        Guard.Rule(fromStoreId != toStoreId, "trf.request.same_store", "The sending and receiving stores must differ.");
        Guard.Rule(!string.IsNullOrWhiteSpace(authority), "trf.request.authority", "The authority reference (order or sanction) is required.");
        Guard.Rule(!string.IsNullOrWhiteSpace(carrier), "trf.request.carrier", "Name the carrier.");
        Guard.Rule(lineCount > 0, "trf.request.no_lines", "Name at least one item to transfer.");
        Guard.Rule(!temporary || returnOn is not null, "trf.request.end_date", "A temporary transfer needs the date it must be back.");
        Guard.Rule(returnOn is null || returnOn >= today, "trf.request.end_date_past", "The return date cannot be in the past.");
        Guard.Rule(temporary || returnOn is null, "trf.request.end_date_permanent", "A return date applies only to a temporary transfer.");
    }
}
