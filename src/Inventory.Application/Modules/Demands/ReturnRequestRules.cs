using Inventory.Application.Common.Errors;
using Inventory.Domain.Modules.Demands;

namespace Inventory.Application.Modules.Demands;

/// <summary>One line as presented to the pure rules. No database types, so these rules cannot move stock or custody.</summary>
public sealed record ReturnLineFacts(
    Guid IssueLineId,
    Guid ItemTypeId,
    string? ExpectedSerial,
    Guid? LotId,
    int ExpectedQuantity,
    int ReceivedQuantity,
    string? ReceivedSerial);

/// <summary>
/// Pure, policy-independent rules of the W3 P1 return request: status transitions, line validation, serial comparison, duplicate
/// detection and the receiver/verifier separation stated in the workflow brief. It decides nothing that is still PENDING authority
/// approval (who acknowledges, approval sequence, cancellation after receipt, controlled-item exceptions) and touches no stock.
/// </summary>
public static class ReturnRequestRules
{
    private static readonly Dictionary<string, string[]> RequestTransitions = new()
    {
        // The brief's step order. CANCELLED from REQUESTED only is a CONSERVATIVE PLACEHOLDER, not approved policy: when cancellation
        // after presentation is allowed is an open question for the authority. Refusing is the fail-closed default; revisit on approval.
        [ReturnRequestStatuses.Requested] = [ReturnRequestStatuses.Presented, ReturnRequestStatuses.Cancelled, ReturnRequestStatuses.Unreturned],
        [ReturnRequestStatuses.Presented] = [ReturnRequestStatuses.Received, ReturnRequestStatuses.Unreturned],
        [ReturnRequestStatuses.Received] = [ReturnRequestStatuses.Verified],
        [ReturnRequestStatuses.Verified] = [ReturnRequestStatuses.Acknowledged],
        [ReturnRequestStatuses.Acknowledged] = [ReturnRequestStatuses.Accounted],
        [ReturnRequestStatuses.Accounted] = [ReturnRequestStatuses.Closed],
        [ReturnRequestStatuses.Closed] = [],
        [ReturnRequestStatuses.Cancelled] = [],
        [ReturnRequestStatuses.Unreturned] = [],
    };

    private static readonly Dictionary<string, string[]> LineTransitions = new()
    {
        [ReturnLineStatuses.Expected] = [ReturnLineStatuses.Received, ReturnLineStatuses.Cancelled],
        [ReturnLineStatuses.Received] = [ReturnLineStatuses.Posted, ReturnLineStatuses.Cancelled],
        [ReturnLineStatuses.Posted] = [],
        [ReturnLineStatuses.Cancelled] = [],
    };

    public static bool CanMoveRequest(string from, string to) => RequestTransitions.TryGetValue(from, out var next) && next.Contains(to);

    public static bool CanMoveLine(string from, string to) => LineTransitions.TryGetValue(from, out var next) && next.Contains(to);

    public static void RequireRequestMove(string from, string to) =>
        Guard.Rule(CanMoveRequest(from, to), "ret.request.bad_transition", $"A return request cannot move from {from} to {to}.");

    public static void RequireLineMove(string from, string to) =>
        Guard.Rule(CanMoveLine(from, to), "ret.line.bad_transition", $"A return line cannot move from {from} to {to}.");

    /// <summary>Checks the lines of a new request: at least one, no issue line twice, sane quantities, serial xor lot.</summary>
    public static void ValidateNewLines(IReadOnlyCollection<ReturnLineFacts> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        Guard.Rule(lines.Count > 0, "ret.request.no_lines", "A return request needs at least one line.");
        Guard.Rule(lines.Select(l => l.IssueLineId).Distinct().Count() == lines.Count, "ret.line.duplicate", "An issue line can appear only once in a return request.");
        foreach (var line in lines)
        {
            Guard.Rule(line.IssueLineId != Guid.Empty, "ret.line.issue_line_required", "Every line must reference an issue line.");
            Guard.Rule(line.ItemTypeId != Guid.Empty, "ret.line.item_type_required", "Every line must name an item type.");
            Guard.Rule(line.LotId != Guid.Empty, "ret.line.lot_invalid", "The lot reference is not valid.");
            Guard.Rule(line.ExpectedSerial is null || !string.IsNullOrWhiteSpace(line.ExpectedSerial), "ret.line.serial_invalid", "The expected serial number is blank.");
            Guard.Rule(line.ExpectedQuantity > 0, "ret.line.quantity", "The expected quantity must be positive.");
            Guard.Rule(!(line.ExpectedSerial is not null && line.LotId is not null), "ret.line.serial_and_lot", "A line is either a serial item or a lot, not both.");
            Guard.Rule(line.ExpectedSerial is null || line.ExpectedQuantity == 1, "ret.line.serial_quantity", "A serial item is returned one at a time.");
            Guard.Rule(line.ReceivedQuantity == 0, "ret.line.already_received", "A new line starts with nothing received.");
        }
    }

    /// <summary>Refuses an issue line that already has an open W3 line (the service must also rely on the database partial unique index).</summary>
    public static void RequireNoOpenDuplicate(IEnumerable<Guid> issueLineIds, IReadOnlySet<Guid> issueLinesWithOpenReturn)
    {
        ArgumentNullException.ThrowIfNull(issueLineIds);
        ArgumentNullException.ThrowIfNull(issueLinesWithOpenReturn);
        Guard.Rule(!issueLineIds.Any(issueLinesWithOpenReturn.Contains), "ret.line.open_return_exists", "An open return request already exists for one of these items.");
    }

    /// <summary>
    /// The presented serial must equal the serial on the original issue record; a different one is refused and nothing is recorded as
    /// received. The comparison is trimmed and case-INSENSITIVE, matching <c>inv_serialized_item.serial_number</c>, whose column uses the
    /// case-insensitive collation, so <c>rif-1</c> and <c>RIF-1</c> are the same item.
    /// </summary>
    public static void RequireSerialMatches(ReturnLineFacts expected, string? presentedSerial)
    {
        ArgumentNullException.ThrowIfNull(expected);
        if (expected.ExpectedSerial is null)
        {
            Guard.Rule(string.IsNullOrWhiteSpace(presentedSerial), "ret.line.serial_not_expected", "This line is not a serial item.");
            return;
        }

        Guard.Rule(!string.IsNullOrWhiteSpace(presentedSerial), "ret.line.serial_required", "The serial number must be entered to receive this item.");
        Guard.Rule(string.Equals(presentedSerial!.Trim(), expected.ExpectedSerial.Trim(), StringComparison.OrdinalIgnoreCase), "ret.line.wrong_serial", "The serial number does not match the original issue record.");
    }

    /// <summary>A received quantity must be positive and not exceed what the line expects; a partial quantity is allowed.</summary>
    public static void RequireReceivableQuantity(ReturnLineFacts line, int quantity)
    {
        ArgumentNullException.ThrowIfNull(line);
        Guard.Rule(quantity > 0, "ret.line.quantity", "The received quantity must be positive.");
        Guard.Rule(quantity <= line.ExpectedQuantity, "ret.line.over_return", "The received quantity exceeds the expected quantity.");
    }

    /// <summary>
    /// The verifier must not be the receiver (workflow brief: the JCO verifies independently). This concerns receive/verify only; the
    /// separation rules for the Kote acknowledgement (D9b/D9c) are PENDING and are deliberately not implemented here.
    /// </summary>
    public static void RequireIndependentVerifier(Guid receivedByUserId, Guid verifierUserId) =>
        Guard.Rule(receivedByUserId != verifierUserId, "ret.verify.same_person", "The person who received the item cannot verify it.");

    /// <summary>Structural validation of a new request: required identifiers and lines only. Reasons, reference rules and authority checks are PENDING (D1, D7).</summary>
    public static void ValidateNewRequest(Guid unitId, Guid personId, Guid reasonValueId, IReadOnlyCollection<ReturnLineFacts> lines)
    {
        Guard.Rule(unitId != Guid.Empty, "ret.request.unit_required", "The unit is required.");
        Guard.Rule(personId != Guid.Empty, "ret.request.person_required", "The soldier is required.");
        Guard.Rule(reasonValueId != Guid.Empty, "ret.request.reason_required", "A return reason is required.");
        ValidateNewLines(lines);
    }

    /// <summary>The soldier must belong to the unit the request is raised for (cross-unit requests are refused). Callers supply the soldier's current unit from the personnel record.</summary>
    public static void RequireSameUnit(Guid requestUnitId, Guid soldierUnitId) =>
        Guard.Rule(requestUnitId == soldierUnitId, "ret.request.cross_unit", "The soldier does not belong to the unit of this request.");

    /// <summary>The quantity to take back must be positive and no more than what is still outstanding on the issue line.</summary>
    public static void RequireWithinOutstanding(int quantity, int outstanding)
    {
        Guard.Rule(quantity > 0, "ret.line.quantity", "The quantity must be positive.");
        Guard.Rule(quantity <= outstanding, "ret.line.exceeds_outstanding", $"Only {outstanding} is still outstanding on this issue line.");
    }
}
