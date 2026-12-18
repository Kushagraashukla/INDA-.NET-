using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Inventory;
using Inventory.Application.Modules.Organization;
using Inventory.Application.Modules.Personnel;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Transactions;

namespace Inventory.Application.Modules.Transactions;

/// <summary>
/// Posts a document (DATABASE_DESIGN §4.6.1, §7): resolves the open accounting period, plans the
/// facet movements per document kind, checks stock and serialized timelines, writes immutable
/// ledger entries and updates the holdings projection, applies register effects, then lets the
/// modules above react, all inside one write transaction. The four facets (ownership, location,
/// custody, assignment) change only as the kind's posting rule says.
/// </summary>
public sealed class PostingEngine(
    ITransactionData data,
    IInventoryData inventory,
    IOrganizationData organization,
    IPersonnelData personnel,
    IAdministrationReader administration,
    IUnitOfWork unitOfWork,
    IClock clock,
    IEnumerable<IDocumentEventHandler> handlers,
    IEnumerable<IPostingCheck> checks,
    IPermanentIssueControls permanentIssue)
{
    /// <summary>Stock movement of one line: from a holding (−) and/or to a facet combination (+).</summary>
    private sealed record Movement(DocumentLine Line, Holding? Source, StockFacets? SourceFacets, StockFacets? Target, int Quantity);

    /// <summary>Posts a DRAFT (no approval applies) or APPROVED document as <paramref name="postedByUserId"/>.</summary>
    public Task PostAsync(TransactionDocument document, Guid postedByUserId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                ArgumentNullException.ThrowIfNull(document);
                Guard.Rule(
                    document.StatusCode is DocumentStatuses.Draft or DocumentStatuses.Approved,
                    "trx.document.not_postable",
                    "Only a draft or approved document can be posted.");

                var lines = await data.GetLinesAsync(document.Id, ct).ConfigureAwait(false);
                var period = await FindOpenPeriodAsync(document, ct).ConfigureAwait(false);
                var movements = await PlanAsync(document, lines, ct).ConfigureAwait(false);
                await CheckSerializedTimelinesAsync(document, movements, ct).ConfigureAwait(false);

                var now = clock.UtcNow;
                var entries = new List<(Movement Move, LedgerEntry? Out, LedgerEntry? In)>();
                foreach (var move in movements)
                {
                    var exit = move.SourceFacets is { } from ? Entry(document, move.Line, from, -move.Quantity, now) : null;
                    var entry = move.Target is { } to ? Entry(document, move.Line, to, move.Quantity, now) : null;
                    entries.Add((move, exit, entry));
                }

                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                await ApplyToHoldingsAsync(entries, ct).ConfigureAwait(false);
                await ApplyRegisterEffectsAsync(document, lines, ct).ConfigureAwait(false);

                document.StatusCode = DocumentStatuses.Posted;
                document.SubmittedAt ??= now;
                document.PostedAt = now;
                document.PostedByUserId = postedByUserId;
                document.AccountingPeriodId = period.Id;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);

                foreach (var handler in handlers)
                {
                    await handler.OnPostedAsync(document, lines, ct).ConfigureAwait(false);
                }

                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    /// <summary>Checks that the document could be posted now, without writing anything.</summary>
    public async Task ValidateAsync(TransactionDocument document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        var lines = await data.GetLinesAsync(document.Id, cancellationToken).ConfigureAwait(false);
        await FindOpenPeriodAsync(document, cancellationToken).ConfigureAwait(false);
        var movements = await PlanAsync(document, lines, cancellationToken).ConfigureAwait(false);
        await CheckSerializedTimelinesAsync(document, movements, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The OPEN period covering the effective date, taken from the document's unit or the nearest
    /// ancestor that keeps periods (the battalion's books, T31). Closed periods reject postings (PD-14).
    /// </summary>
    private async Task<AccountingPeriod> FindOpenPeriodAsync(TransactionDocument document, CancellationToken cancellationToken)
    {
        var date = await administration.ToLocalDateAsync(document.EffectiveAt, cancellationToken).ConfigureAwait(false);
        var units = new List<Guid> { document.UnitId };
        units.AddRange(await organization.GetAncestorIdsAsync(document.UnitId, cancellationToken).ConfigureAwait(false));
        foreach (var unitId in units)
        {
            var periods = await data.GetPeriodsAsync(unitId, cancellationToken).ConfigureAwait(false);
            if (periods.Count == 0)
            {
                continue;
            }

            var period = periods.FirstOrDefault(p => p.Covers(date))
                ?? throw new BusinessRuleException("trx.period.missing", $"No accounting period covers {date:yyyy-MM-dd}.");
            Guard.Rule(period.StatusCode == PeriodStatuses.Open, "trx.period.closed", $"The accounting period covering {date:yyyy-MM-dd} is closed.");
            return period;
        }

        throw new BusinessRuleException("trx.period.missing", $"No accounting period covers {date:yyyy-MM-dd}.");
    }

    private async Task<List<Movement>> PlanAsync(TransactionDocument document, IReadOnlyList<DocumentLine> lines, CancellationToken cancellationToken)
    {
        var used = new Dictionary<Guid, int>();
        var movements = new List<Movement>();
        foreach (var check in checks)
        {
            await check.CheckAsync(document, lines, cancellationToken).ConfigureAwait(false);
        }

        if (document.DocumentKindCode == DocumentKinds.Receipt && document.DispatchDocumentId is { } dispatchId)
        {
            await PlanDispatchReceiptAsync(document, dispatchId, lines, used, movements, cancellationToken).ConfigureAwait(false);
            return movements;
        }

        if (document.DocumentKindCode == DocumentKinds.Reversal)
        {
            await PlanReversalAsync(document, lines, used, movements, cancellationToken).ConfigureAwait(false);
            return movements;
        }

        foreach (var line in lines)
        {
            await CheckSerialStatusAsync(document, line, cancellationToken).ConfigureAwait(false);
            await CheckIssueAllowedAsync(document, line, cancellationToken).ConfigureAwait(false);
            var related = line.RelatedLineId is { } relatedId ? await data.FindLineAsync(relatedId, cancellationToken).ConfigureAwait(false) : null;
            await CheckOutstandingAsync(document, line, related, cancellationToken).ConfigureAwait(false);

            switch (document.DocumentKindCode)
            {
                case DocumentKinds.OpeningBalance or DocumentKinds.Receipt or DocumentKinds.AdjustmentIncrease:
                {
                    var custodian = await TargetCustodianAsync(document, document.ToStoreId!.Value, cancellationToken).ConfigureAwait(false);
                    var presence = document.DocumentKindCode == DocumentKinds.AdjustmentIncrease
                        ? document.PresenceCode ?? HoldingPresences.InStore
                        : HoldingPresences.InStore;
                    var target = new StockFacets(line.ItemTypeId, line.SerializedItemId, line.LotId, document.OwnerUnitId!.Value,
                        document.ToStoreId.Value, presence, custodian.AppointmentId, custodian.PersonId, null, null);
                    movements.Add(new Movement(line, null, null, target, line.Quantity));
                    break;
                }

                case DocumentKinds.Transfer when document.IsDispatch:
                    // Dispatch: the stock stays in the sending store, with its owner and custodian, until a receipt takes it in.
                    await TakeAsync(line, Query(line) with { StoreId = document.FromStoreId, OwnerUnitId = document.OwnerUnitId, PresenceCode = HoldingPresences.InStore },
                        line.Quantity, f => f with { PresenceCode = HoldingPresences.InTransit }, used, movements, cancellationToken).ConfigureAwait(false);
                    break;

                case DocumentKinds.Transfer:
                {
                    var custodian = await TargetCustodianAsync(document, document.ToStoreId!.Value, cancellationToken).ConfigureAwait(false);
                    await TakeAsync(line, Query(line) with { StoreId = document.FromStoreId, OwnerUnitId = document.OwnerUnitId, PresenceCode = HoldingPresences.InStore },
                        line.Quantity, f => f.WithCustodian(custodian.AppointmentId, custodian.PersonId) with { StoreId = document.ToStoreId.Value },
                        used, movements, cancellationToken).ConfigureAwait(false);
                    break;
                }

                case DocumentKinds.OwnershipTransfer:
                    await TakeAsync(line, Query(line) with { StoreId = document.FromStoreId, ExcludeOwnerUnitId = document.OwnerUnitId },
                        line.Quantity, f => f with { OwnerUnitId = document.OwnerUnitId!.Value }, used, movements, cancellationToken).ConfigureAwait(false);
                    break;

                case DocumentKinds.CustodyChange:
                    await TakeAsync(line, Query(line) with { StoreId = document.FromStoreId, OwnerUnitId = document.OwnerUnitId },
                        line.Quantity, f => f.WithCustodian(document.ToCustodianAppointmentId, document.ToCustodianPersonId),
                        used, movements, cancellationToken).ConfigureAwait(false);
                    break;

                case DocumentKinds.Issue:
                    await TakeAsync(line, Query(line) with
                    {
                        StoreId = document.FromStoreId, OwnerUnitId = document.OwnerUnitId, PresenceCode = HoldingPresences.InStore, Assignee = AssigneeMatch.Unassigned,
                    }, line.Quantity, f => f.WithAssignee(line.PersonId, line.TeamId), used, movements, cancellationToken).ConfigureAwait(false);
                    break;

                case DocumentKinds.Return:
                    await TakeAsync(line, Query(line) with
                    {
                        StoreId = document.FromStoreId, PresenceCode = HoldingPresences.InStore, Assignee = AssigneeMatch.Exact,
                        AssignedPersonId = related!.PersonId, AssignedTeamId = related.TeamId,
                    }, line.Quantity, f => f.WithAssignee(null, null), used, movements, cancellationToken).ConfigureAwait(false);
                    break;

                case DocumentKinds.DutyOut:
                    await TakeAsync(line, Query(line) with { StoreId = document.FromStoreId, OwnerUnitId = document.OwnerUnitId, PresenceCode = HoldingPresences.InStore },
                        line.Quantity, f => f with { PresenceCode = HoldingPresences.OutOnDuty }, used, movements, cancellationToken).ConfigureAwait(false);
                    break;

                case DocumentKinds.DutyIn:
                {
                    var query = Query(line) with { StoreId = document.FromStoreId, PresenceCode = HoldingPresences.OutOnDuty };
                    var returned = line.QuantityReturned ?? line.Quantity;
                    if (returned > 0)
                    {
                        await TakeAsync(line, query, returned, f => f with { PresenceCode = HoldingPresences.InStore }, used, movements, cancellationToken).ConfigureAwait(false);
                    }

                    if (line.QuantityExpended is > 0 and var expended)
                    {
                        await TakeAsync(line, query, expended, null, used, movements, cancellationToken).ConfigureAwait(false);
                    }

                    break;
                }

                case DocumentKinds.MaintenanceOut:
                    await TakeAsync(line, Query(line) with { StoreId = document.FromStoreId, OwnerUnitId = document.OwnerUnitId, PresenceCode = HoldingPresences.InStore },
                        line.Quantity, f => f with { PresenceCode = HoldingPresences.AwayForMaintenance }, used, movements, cancellationToken).ConfigureAwait(false);
                    break;

                case DocumentKinds.MaintenanceIn:
                    await TakeAsync(line, Query(line) with { StoreId = document.FromStoreId, PresenceCode = HoldingPresences.AwayForMaintenance },
                        line.Quantity, f => f with { PresenceCode = HoldingPresences.InStore }, used, movements, cancellationToken).ConfigureAwait(false);
                    break;

                case DocumentKinds.AdjustmentDecrease or DocumentKinds.WriteOff:
                    await TakeAsync(line, Query(line) with
                    {
                        StoreId = document.FromStoreId, OwnerUnitId = document.OwnerUnitId, PresenceCode = document.PresenceCode ?? HoldingPresences.InStore,
                    }, line.Quantity, null, used, movements, cancellationToken).ConfigureAwait(false);
                    break;

                case DocumentKinds.IdentifierCorrection:
                    break;

                default:
                    throw new BusinessRuleException("trx.kind.unknown", $"Unknown document kind '{document.DocumentKindCode}'.");
            }
        }

        return movements;
    }

    /// <summary>
    /// Receipt against a dispatch: each line takes exactly the in-transit stock of its dispatch line
    /// into the destination store (custodian: the receipt's, else the store's default). Ownership and
    /// assignment are unchanged and no stock is created.
    /// </summary>
    private async Task PlanDispatchReceiptAsync(
        TransactionDocument document, Guid dispatchId, IReadOnlyList<DocumentLine> lines, Dictionary<Guid, int> used, List<Movement> movements, CancellationToken cancellationToken)
    {
        var dispatch = Guard.Found(await data.FindDocumentAsync(dispatchId, cancellationToken).ConfigureAwait(false), "Document", dispatchId);
        Guard.Rule(dispatch.IsDispatch && dispatch.StatusCode == DocumentStatuses.Posted, "trx.dispatch.not_posted", "Only a posted dispatch can be received.");
        Guard.Rule(!await data.IsReversedAsync(dispatch.Id, cancellationToken).ConfigureAwait(false), "trx.dispatch.reversed", "The dispatch has been reversed.");
        var dispatchLines = await data.GetLinesAsync(dispatch.Id, cancellationToken).ConfigureAwait(false);
        Guard.Rule(
            lines.Count == dispatchLines.Count && lines.All(l => dispatchLines.Any(d => d.Id == l.RelatedLineId && d.Quantity == l.Quantity && d.ItemTypeId == l.ItemTypeId
                && d.SerializedItemId == l.SerializedItemId && d.LotId == l.LotId)),
            "trx.dispatch.mismatch",
            "The receipt must take in exactly the dispatched lines.");

        var custodian = await TargetCustodianAsync(document, document.ToStoreId!.Value, cancellationToken).ConfigureAwait(false);
        foreach (var line in lines)
        {
            await CheckSerialStatusAsync(document, line, cancellationToken).ConfigureAwait(false);
            await TakeAsync(line, Query(line) with { StoreId = dispatch.FromStoreId, OwnerUnitId = dispatch.OwnerUnitId, PresenceCode = HoldingPresences.InTransit },
                line.Quantity,
                f => f.WithCustodian(custodian.AppointmentId, custodian.PersonId) with { StoreId = document.ToStoreId.Value, PresenceCode = HoldingPresences.InStore },
                used, movements, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// A reversal negates every ledger entry of the original document (§4.6.1). A serialized line that the original moved with exactly one
    /// exit and one entry of equal quantity (return, duty in, issue, transfer, ...) is reversed as ONE movement from the entry position
    /// back to the exit position, mirroring how it was posted. Planned as two separate movements the re-entry would precede the exit it
    /// depends on, and the serialized timeline (§7.2.5) would refuse the item as being in two places at once. The timeline rule itself is
    /// unchanged. Quantity, lot and any other shape keep the per-entry reversal.
    /// </summary>
    private async Task PlanReversalAsync(
        TransactionDocument document, IReadOnlyList<DocumentLine> lines, Dictionary<Guid, int> used, List<Movement> movements, CancellationToken cancellationToken)
    {
        var originalId = document.ReversesDocumentId!.Value;
        var original = Guard.Found(await data.FindDocumentAsync(originalId, cancellationToken).ConfigureAwait(false), "Document", originalId);
        Guard.Rule(original.StatusCode == DocumentStatuses.Posted, "trx.reversal.not_posted", "Only a posted document can be reversed.");
        var lineByOriginal = lines.ToDictionary(l => l.RelatedLineId!.Value);
        var ledger = await data.GetLedgerEntriesAsync(originalId, cancellationToken).ConfigureAwait(false);
        var paired = new HashSet<long>();
        foreach (var entry in ledger)
        {
            var line = lineByOriginal[entry.DocumentLineId];
            if (paired.Contains(entry.EntrySeq))
            {
                continue;
            }

            if (line.SerializedItemId is not null)
            {
                var siblings = ledger.Where(e => e.DocumentLineId == entry.DocumentLineId).ToList();
                if (siblings.Count == 2 && siblings.Count(e => e.QuantityDelta < 0) == 1 && siblings.Sum(e => e.QuantityDelta) == 0)
                {
                    var exit = siblings.Single(e => e.QuantityDelta < 0);
                    var enter = siblings.Single(e => e.QuantityDelta > 0);
                    var pairHolding = await data.FindHoldingAsync(enter.Facets, cancellationToken).ConfigureAwait(false);
                    var pairAvailable = pairHolding is null ? 0 : pairHolding.Quantity - used.GetValueOrDefault(pairHolding.Id);
                    Guard.Rule(
                        pairAvailable >= enter.QuantityDelta,
                        "trx.reversal.stock_moved",
                        $"Line {line.LineNo}: the stock this document moved has moved on since; reverse the later documents first.");
                    used[pairHolding!.Id] = used.GetValueOrDefault(pairHolding.Id) + enter.QuantityDelta;
                    movements.Add(new Movement(line, pairHolding, enter.Facets, exit.Facets, enter.QuantityDelta));
                    paired.Add(exit.EntrySeq);
                    paired.Add(enter.EntrySeq);
                    continue;
                }
            }

            if (entry.QuantityDelta < 0)
            {
                movements.Add(new Movement(line, null, null, entry.Facets, -entry.QuantityDelta));
                continue;
            }

            var holding = await data.FindHoldingAsync(entry.Facets, cancellationToken).ConfigureAwait(false);
            var available = holding is null ? 0 : holding.Quantity - used.GetValueOrDefault(holding.Id);
            Guard.Rule(
                available >= entry.QuantityDelta,
                "trx.reversal.stock_moved",
                $"Line {line.LineNo}: the stock this document moved has moved on since; reverse the later documents first.");
            used[holding!.Id] = used.GetValueOrDefault(holding.Id) + entry.QuantityDelta;
            movements.Add(new Movement(line, holding, entry.Facets, null, entry.QuantityDelta));
        }
    }

    private static HoldingQuery Query(DocumentLine line) => new(line.ItemTypeId, line.SerializedItemId, line.LotId);

    /// <summary>Allocates <paramref name="quantity"/> from matching holdings in a stable order and records the movements.</summary>
    private async Task TakeAsync(
        DocumentLine line, HoldingQuery query, int quantity, Func<StockFacets, StockFacets>? target,
        Dictionary<Guid, int> used, List<Movement> movements, CancellationToken cancellationToken)
    {
        var remaining = quantity;
        var picks = new List<(Holding Holding, int Take)>();
        foreach (var holding in await data.FindHoldingsAsync(query, cancellationToken).ConfigureAwait(false))
        {
            var available = holding.Quantity - used.GetValueOrDefault(holding.Id);
            if (available <= 0)
            {
                continue;
            }

            var take = Math.Min(available, remaining);
            picks.Add((holding, take));
            remaining -= take;
            if (remaining == 0)
            {
                break;
            }
        }

        if (remaining > 0)
        {
            var itemType = await inventory.FindItemTypeAsync(line.ItemTypeId, cancellationToken).ConfigureAwait(false);
            throw new BusinessRuleException(
                "trx.stock.insufficient",
                $"Line {line.LineNo}: insufficient stock of {itemType?.ItemCode} at the required position ({quantity - remaining} available, {quantity} required).");
        }

        foreach (var (holding, take) in picks)
        {
            used[holding.Id] = used.GetValueOrDefault(holding.Id) + take;
            var from = StockFacets.Of(holding);
            movements.Add(new Movement(line, holding, from, target?.Invoke(from), take));
        }
    }

    /// <summary>Custodian for stock entering a store: the document's, else the store's default appointment (V-20).</summary>
    private async Task<(Guid? AppointmentId, Guid? PersonId)> TargetCustodianAsync(TransactionDocument document, Guid storeId, CancellationToken cancellationToken)
    {
        if (document.ToCustodianAppointmentId is not null || document.ToCustodianPersonId is not null)
        {
            return (document.ToCustodianAppointmentId, document.ToCustodianPersonId);
        }

        var store = Guard.Found(await organization.FindStoreAsync(storeId, cancellationToken).ConfigureAwait(false), "Store", storeId);
        Guard.Rule(
            store.CustodianAppointmentId is not null,
            "trx.custodian.missing",
            $"Store {store.StoreCode} has no custodian appointment; name a custodian on the document or set the store's custodian first.");
        return (store.CustodianAppointmentId, null);
    }

    /// <summary>PD-15: serialized items enter only through a receipt or opening balance; afterwards they must be on charge.</summary>
    private async Task CheckSerialStatusAsync(TransactionDocument document, DocumentLine line, CancellationToken cancellationToken)
    {
        if (line.SerializedItemId is not { } serialId)
        {
            return;
        }

        var item = Guard.Found(await inventory.FindSerializedItemAsync(serialId, cancellationToken).ConfigureAwait(false), "Serialized item", serialId);
        if (document.DocumentKindCode is DocumentKinds.Receipt or DocumentKinds.OpeningBalance && document.DispatchDocumentId is null)
        {
            Guard.Rule(item.ChargeStatusCode == ChargeStatuses.Pending, "trx.serial.not_pending", $"Serial {item.SerialNumber} has already been taken on charge.");
            return;
        }

        Guard.Rule(item.ChargeStatusCode == ChargeStatuses.OnCharge, "trx.serial.not_on_charge", $"Serial {item.SerialNumber} is not on charge.");
    }

    /// <summary>PD-07: issues to a flagged person are blocked only when <c>BLOCK_ISSUE_TO_FLAGGED</c> is on.</summary>
    private async Task CheckIssueAllowedAsync(TransactionDocument document, DocumentLine line, CancellationToken cancellationToken)
    {
        if (document.DocumentKindCode == DocumentKinds.Issue && line.SerializedItemId is { } reservedSerial)
        {
            Guard.Rule(
                !await permanentIssue.IsReservedForAnotherAsync(reservedSerial, document.Id, cancellationToken).ConfigureAwait(false),
                "trx.serial.reserved",
                "The serial is reserved for a permanent-issue demand and can be issued only on that demand's voucher.");
        }

        if (document.DocumentKindCode != DocumentKinds.Issue || line.PersonId is not { } personId
            || !await administration.GetBooleanAsync(SettingKeys.BlockIssueToFlagged, false, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        Guard.Rule(
            !await personnel.HasOpenFlagAsync(personId, cancellationToken).ConfigureAwait(false),
            "trx.issue.person_flagged",
            "Issues to a person with an open flag are blocked by the BLOCK_ISSUE_TO_FLAGGED setting.");
    }

    /// <summary>Partial returns: the outstanding quantity of the earlier line is derived and may not be exceeded.</summary>
    private async Task CheckOutstandingAsync(TransactionDocument document, DocumentLine line, DocumentLine? related, CancellationToken cancellationToken)
    {
        if (related is null || DocumentKinds.RelatedKind(document.DocumentKindCode) is null)
        {
            return;
        }

        var relatedDocument = await data.FindDocumentAsync(related.DocumentId, cancellationToken).ConfigureAwait(false);
        Guard.Rule(
            relatedDocument?.StatusCode == DocumentStatuses.Posted && !await data.IsReversedAsync(related.DocumentId, cancellationToken).ConfigureAwait(false),
            "trx.related.not_posted",
            $"Line {line.LineNo}: the referenced line is not on a posted, unreversed document.");
        var accounted = await data.GetAccountedQuantityAsync(related.Id, document.DocumentKindCode, cancellationToken).ConfigureAwait(false);
        var outstanding = related.Quantity - accounted;
        Guard.Rule(
            line.Quantity <= outstanding,
            "trx.related.exceeds_outstanding",
            $"Line {line.LineNo}: only {outstanding} of the referenced line is still outstanding.");
    }

    /// <summary>§7.2.5: replay each serialized item's ledger including the new entries; reject impossible histories.</summary>
    private async Task CheckSerializedTimelinesAsync(TransactionDocument document, IReadOnlyList<Movement> movements, CancellationToken cancellationToken)
    {
        var order = long.MaxValue - (2L * movements.Count);
        var planned = new List<(Guid Serial, DateTime At, long Order, StockFacets Facets, int Delta)>();
        foreach (var move in movements.Where(m => m.Line.SerializedItemId is not null))
        {
            if (move.SourceFacets is { } from)
            {
                planned.Add((move.Line.SerializedItemId!.Value, document.EffectiveAt, order++, from, -move.Quantity));
            }

            if (move.Target is { } to)
            {
                planned.Add((move.Line.SerializedItemId!.Value, document.EffectiveAt, order++, to, move.Quantity));
            }
        }

        foreach (var group in planned.GroupBy(p => p.Serial))
        {
            var history = await data.GetSerializedItemLedgerAsync(group.Key, cancellationToken).ConfigureAwait(false);
            var timeline = history.Select(e => (e.EffectiveAt, e.EntrySeq, e.Facets, e.QuantityDelta))
                .Concat(group.Select(p => (p.At, p.Order, p.Facets, p.Delta)));
            if (SerializedTimeline.FindViolation(timeline) is { } violation)
            {
                throw new BusinessRuleException("trx.timeline", $"This posting would make the item's history impossible: {violation}");
            }
        }
    }

    private LedgerEntry Entry(TransactionDocument document, DocumentLine line, StockFacets facets, int delta, DateTime postedAt)
    {
        var entry = new LedgerEntry
        {
            DocumentId = document.Id,
            DocumentLineId = line.Id,
            ItemTypeId = facets.ItemTypeId,
            SerializedItemId = facets.SerializedItemId,
            LotId = facets.LotId,
            OwnerUnitId = facets.OwnerUnitId,
            StoreId = facets.StoreId,
            PresenceCode = facets.PresenceCode,
            CustodianAppointmentId = facets.CustodianAppointmentId,
            CustodianPersonId = facets.CustodianPersonId,
            AssignedPersonId = facets.AssignedPersonId,
            AssignedTeamId = facets.AssignedTeamId,
            QuantityDelta = delta,
            EffectiveAt = document.EffectiveAt,
            PostedAt = postedAt,
        };
        data.Add(entry);
        return entry;
    }

    /// <summary>
    /// Applies saved ledger entries to the projection. A row that moves completely to a new facet
    /// combination is updated in place (keeps the serialized unique index valid); rows reaching
    /// zero are deleted, because the projection holds positive quantities only.
    /// </summary>
    private async Task ApplyToHoldingsAsync(IReadOnlyList<(Movement Move, LedgerEntry? Out, LedgerEntry? In)> entries, CancellationToken cancellationToken)
    {
        var located = new Dictionary<StockFacets, Holding>();
        foreach (var (move, exit, entry) in entries)
        {
            var source = move.Source;
            if (entry is not null)
            {
                var target = await LocateAsync(move.Target!, located, cancellationToken).ConfigureAwait(false);
                if (source is not null && target is null && source.Quantity == move.Quantity)
                {
                    located.Remove(move.SourceFacets!);
                    Assign(source, move.Target!);
                    source.LastEntrySeq = entry.EntrySeq;
                    located[move.Target!] = source;
                    continue;
                }

                if (target is null)
                {
                    target = move.Target!.ToHolding(0, entry.EntrySeq);
                    data.Add(target);
                }

                target.Quantity += move.Quantity;
                target.LastEntrySeq = entry.EntrySeq;
                located[move.Target!] = target;
            }

            if (source is not null)
            {
                source.Quantity -= move.Quantity;
                source.LastEntrySeq = exit!.EntrySeq;
                located[move.SourceFacets!] = source;
            }
        }

        foreach (var empty in located.Values.Where(h => h.Quantity == 0).Distinct())
        {
            data.Remove(empty);
        }
    }

    private async Task<Holding?> LocateAsync(StockFacets facets, Dictionary<StockFacets, Holding> located, CancellationToken cancellationToken)
    {
        if (located.TryGetValue(facets, out var known))
        {
            return known;
        }

        // A tracked row returned by the query may already have moved in memory; only an exact match counts.
        var holding = await data.FindHoldingAsync(facets, cancellationToken).ConfigureAwait(false);
        return holding is not null && StockFacets.Of(holding) == facets ? holding : null;
    }

    private static void Assign(Holding holding, StockFacets facets)
    {
        holding.OwnerUnitId = facets.OwnerUnitId;
        holding.StoreId = facets.StoreId;
        holding.PresenceCode = facets.PresenceCode;
        holding.CustodianAppointmentId = facets.CustodianAppointmentId;
        holding.CustodianPersonId = facets.CustodianPersonId;
        holding.AssignedPersonId = facets.AssignedPersonId;
        holding.AssignedTeamId = facets.AssignedTeamId;
    }

    /// <summary>Register effects of posting: charge status (receipt, write-off and their reversal) and identifier corrections.</summary>
    private async Task ApplyRegisterEffectsAsync(TransactionDocument document, IReadOnlyList<DocumentLine> lines, CancellationToken cancellationToken)
    {
        var kind = document.DocumentKindCode;
        var (from, to) = (string.Empty, string.Empty);
        if (kind == DocumentKinds.Reversal)
        {
            var original = await data.FindDocumentAsync(document.ReversesDocumentId!.Value, cancellationToken).ConfigureAwait(false);
            kind = original!.DispatchDocumentId is null ? original.DocumentKindCode : DocumentKinds.Transfer; // a dispatch receipt never changed the charge
            (from, to) = kind switch
            {
                DocumentKinds.Receipt or DocumentKinds.OpeningBalance => (ChargeStatuses.OnCharge, ChargeStatuses.Pending),
                DocumentKinds.WriteOff => (ChargeStatuses.StruckOff, ChargeStatuses.OnCharge),
                _ => (string.Empty, string.Empty),
            };
        }
        else
        {
            (from, to) = (document.DispatchDocumentId is null ? kind : DocumentKinds.Transfer) switch
            {
                DocumentKinds.Receipt or DocumentKinds.OpeningBalance => (ChargeStatuses.Pending, ChargeStatuses.OnCharge),
                DocumentKinds.WriteOff => (ChargeStatuses.OnCharge, ChargeStatuses.StruckOff),
                _ => (string.Empty, string.Empty),
            };
        }

        if (to.Length > 0)
        {
            foreach (var serialId in lines.Where(l => l.SerializedItemId is not null).Select(l => l.SerializedItemId!.Value))
            {
                var item = await inventory.FindSerializedItemAsync(serialId, cancellationToken).ConfigureAwait(false);
                Guard.Rule(item!.ChargeStatusCode == from, "trx.serial.status", $"Serial {item.SerialNumber} is not {from}.");
                item.ChargeStatusCode = to;
            }
        }

        if (document.DocumentKindCode == DocumentKinds.IdentifierCorrection)
        {
            foreach (var correction in await data.GetIdentifierCorrectionsAsync(document.Id, cancellationToken).ConfigureAwait(false))
            {
                await ApplyCorrectionAsync(correction, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task ApplyCorrectionAsync(IdentifierCorrection correction, CancellationToken cancellationToken)
    {
        var item = Guard.Found(
            await inventory.FindSerializedItemAsync(correction.SerializedItemId, cancellationToken).ConfigureAwait(false), "Serialized item", correction.SerializedItemId);
        if (correction.IdentifierTypeValueId is not { } typeId)
        {
            Guard.Rule(item.SerialNumber == correction.OldValue, "trx.correction.stale", $"Serial {item.SerialNumber} no longer has the value being corrected.");
            item.SerialNumber = correction.NewValue;
            return;
        }

        var identifier = await inventory.FindIdentifierAsync(item.Id, typeId, cancellationToken).ConfigureAwait(false);
        Guard.Rule(
            identifier is not null && identifier.IdentifierValue == correction.OldValue,
            "trx.correction.stale",
            $"Serial {item.SerialNumber} no longer has the identifier value being corrected.");
        identifier!.IdentifierValue = correction.NewValue;
    }
}
