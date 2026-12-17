using Inventory.Application.Common.Errors;
using Inventory.Domain.Modules.Demands;

namespace Inventory.Application.Modules.Demands;

/// <summary>The request as the presentation and receiving rules see it. Plain values, no database types.</summary>
public sealed record ReturnRequestState(Guid RequestId, string StatusCode, Guid UnitId);

/// <summary>One line of that request: its own id and status plus the facts the existing rules already use.</summary>
public sealed record ReturnLineState(Guid LineId, string StatusCode, ReturnLineFacts Facts);

/// <summary>
/// What the soldier puts on the counter for one line. A serial item is identified by <see cref="Serial"/>, a lot item by
/// <see cref="LotId"/>; giving both is refused.
/// </summary>
public sealed record PresentedItem(Guid LineId, int Quantity, string? Serial, Guid? LotId);

/// <summary>The outcome of a valid receipt. Nothing is persisted by the rules; a later step stores it.</summary>
/// <param name="ReceivedSerial">The serial as recorded on the issue (the match is case-insensitive); null for lot items.</param>
/// <param name="ShortBy">What was expected but not received on this line. A shortfall is only reported; what happens to it is PENDING (D2).</param>
public sealed record ReceiptDecision(Guid LineId, int ReceivedQuantity, string? ReceivedSerial, int ShortBy);

/// <summary>
/// Pure rules for the soldier presenting the items and the Kote receiving them (W3 P3). They decide nothing that is still PENDING
/// authority approval: who may receive or verify, what happens to a shortfall, cancellation after presentation, and acknowledgement.
/// Checks run in a fixed order so the same input always gives the same error code. Existing rules
/// (<see cref="ReturnRequestRules"/>) are reused, not repeated.
/// </summary>
public static class ReturnReceivingRules
{
    /// <summary>
    /// A request can be presented once, while it is REQUESTED, and presentation covers every line still EXPECTED.
    /// Presentation carries no quantities, so it cannot change an expected quantity.
    /// </summary>
    public static void ValidatePresentation(ReturnRequestState? request, IReadOnlyCollection<ReturnLineState> lines, IReadOnlyCollection<Guid> presentedLineIds)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(presentedLineIds);
        var found = RequireRequest(request);
        Guard.Rule(found.StatusCode != ReturnRequestStatuses.Cancelled, "ret.present.cancelled", "A cancelled return request cannot be presented.");
        Guard.Rule(found.StatusCode != ReturnRequestStatuses.Closed, "ret.present.closed", "A closed return request cannot be presented.");
        Guard.Rule(ReturnRequestStatuses.All.Contains(found.StatusCode), "ret.request.status_invalid", "The return request has an unknown status.");
        Guard.Rule(found.StatusCode == ReturnRequestStatuses.Requested, "ret.present.already_presented", "This return request has already been presented.");

        Guard.Rule(presentedLineIds.Count > 0, "ret.present.no_lines", "At least one line must be presented.");
        Guard.Rule(presentedLineIds.Distinct().Count() == presentedLineIds.Count, "ret.present.duplicate_line", "A line can be presented only once.");
        foreach (var id in presentedLineIds)
        {
            var line = lines.FirstOrDefault(l => l.LineId == id);
            Guard.Rule(line is not null, "ret.line.not_found", "The line does not belong to this return request.");
            Guard.Rule(line!.StatusCode == ReturnLineStatuses.Expected, "ret.present.line_not_open", "Only a line that is still expected can be presented.");
        }

        var open = lines.Where(l => l.StatusCode == ReturnLineStatuses.Expected).Select(l => l.LineId);
        Guard.Rule(open.All(presentedLineIds.Contains), "ret.present.incomplete", "Every expected line of the request must be presented.");
    }

    /// <summary>
    /// The unit receiving must be the request's unit or a unit above it (the same scope convention as access grants: a grant at a unit
    /// covers the units below it). Which unit's Kote is authorised is PENDING; this only keeps a receipt inside its scope.
    /// </summary>
    public static void RequireReceivingUnitInScope(Guid receivingUnitId, Guid requestUnitId, IReadOnlyCollection<Guid> requestUnitAncestorIds)
    {
        ArgumentNullException.ThrowIfNull(requestUnitAncestorIds);
        Guard.Rule(receivingUnitId != Guid.Empty, "ret.receive.unit_required", "The receiving unit is required.");
        Guard.Rule(receivingUnitId == requestUnitId || requestUnitAncestorIds.Contains(receivingUnitId), "ret.receive.cross_unit", "The receiving unit has no scope over the unit of this request.");
    }

    /// <summary>
    /// Validates the receipt of one presented line. Receiving needs a PRESENTED request and an EXPECTED line, happens once per line
    /// (a smaller quantity is a partial receipt, recorded with its shortfall), and compares the serial or lot with the issue record.
    /// </summary>
    /// <param name="outstandingOnIssueLine">What is still outstanding on the issue line now; the received quantity may not exceed it.</param>
    /// <param name="requestUnitAncestorIds">The units above the request's unit, from the organization data.</param>
    public static ReceiptDecision ValidateReceipt(
        ReturnRequestState? request,
        IReadOnlyCollection<ReturnLineState> lines,
        PresentedItem? item,
        Guid receivingUnitId,
        IReadOnlyCollection<Guid> requestUnitAncestorIds,
        int outstandingOnIssueLine)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(requestUnitAncestorIds);
        var found = RequireRequest(request);
        Guard.Rule(found.StatusCode != ReturnRequestStatuses.Requested, "ret.receive.not_presented", "The items have not been presented yet.");
        Guard.Rule(found.StatusCode != ReturnRequestStatuses.Cancelled, "ret.receive.request_cancelled", "A cancelled return request cannot be received.");
        Guard.Rule(found.StatusCode != ReturnRequestStatuses.Closed, "ret.receive.request_closed", "A closed return request cannot be received.");
        Guard.Rule(found.StatusCode == ReturnRequestStatuses.Presented, "ret.receive.wrong_status", "This return request is no longer open for receiving.");

        Guard.Rule(item is not null, "ret.receive.item_required", "The presented item is required.");
        var line = lines.FirstOrDefault(l => l.LineId == item!.LineId);
        Guard.Rule(line is not null, "ret.line.not_found", "The line does not belong to this return request.");
        Guard.Rule(line!.StatusCode != ReturnLineStatuses.Cancelled, "ret.receive.line_cancelled", "A cancelled line cannot be received.");
        Guard.Rule(line.StatusCode == ReturnLineStatuses.Expected && line.Facts.ReceivedQuantity == 0, "ret.receive.duplicate", "This line has already been received.");

        RequireReceivingUnitInScope(receivingUnitId, found.UnitId, requestUnitAncestorIds);

        var facts = line.Facts;
        Guard.Rule(!(!string.IsNullOrWhiteSpace(item!.Serial) && item.LotId is not null), "ret.receive.serial_and_lot", "A line is identified by a serial number or a lot, not both.");
        ReturnRequestRules.RequireSerialMatches(facts, item.Serial);
        RequireLotMatches(facts, item.LotId);

        ReturnRequestRules.RequireReceivableQuantity(facts, item.Quantity);
        Guard.Rule(item.Quantity <= outstandingOnIssueLine, "ret.line.exceeds_outstanding", $"Only {Math.Max(outstandingOnIssueLine, 0)} is still outstanding on the issue line.");

        return new ReceiptDecision(line.LineId, item.Quantity, facts.ExpectedSerial?.Trim(), facts.ExpectedQuantity - item.Quantity);
    }

    /// <summary>A lot line needs its own lot presented; a line without a lot refuses one.</summary>
    public static void RequireLotMatches(ReturnLineFacts expected, Guid? presentedLotId)
    {
        ArgumentNullException.ThrowIfNull(expected);
        if (expected.LotId is null)
        {
            Guard.Rule(presentedLotId is null, "ret.line.lot_not_expected", "This line is not a lot item.");
            return;
        }

        Guard.Rule(presentedLotId is not null && presentedLotId != Guid.Empty, "ret.line.lot_required", "The lot must be given to receive this item.");
        Guard.Rule(presentedLotId == expected.LotId, "ret.line.wrong_lot", "The lot does not match the original issue record.");
    }

    private static ReturnRequestState RequireRequest(ReturnRequestState? request)
    {
        Guard.Rule(request is not null && request.RequestId != Guid.Empty, "ret.request.not_found", "The return request does not exist.");
        return request!;
    }
}
