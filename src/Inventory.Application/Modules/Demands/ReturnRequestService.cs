using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Identity;
using Inventory.Application.Modules.Inventory;
using Inventory.Application.Modules.Maintenance;
using Inventory.Application.Modules.Organization;
using Inventory.Application.Modules.Personnel;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Demands;
using Inventory.Domain.Modules.Maintenance;
using Inventory.Domain.Modules.Reconciliation;
using Inventory.Domain.Modules.Transactions;

namespace Inventory.Application.Modules.Demands;

/// <summary>
/// W3 return / take back an item. The eight steps of the workflow, each by its own role and each refused for anyone else:
/// <list type="number">
/// <item>Company Havildar raises the request with a reason (<see cref="CreateAsync"/>, <c>ret.raise</c>).</item>
/// <item>The soldier brings the items to the Kote (<see cref="PresentAsync"/>).</item>
/// <item>Kote NCO receives each line and compares serial and lot with the issue record; the RETURN voucher is drafted
///   (<see cref="ReceiveAsync"/>, <c>ret.receive</c>). A wrong serial or a missing item is refused and a W7 discrepancy is opened at once.</item>
/// <item>Condition check by the Kote NCO or the Armourer (<see cref="RecordConditionAsync"/>); a damaged item goes to maintenance (W4, <see cref="ReportDefectAsync"/>).</item>
/// <item>Kote JCO verifies and countersigns, never the person who received (<see cref="VerifyAsync"/>, <c>ret.verify</c>).</item>
/// <item>The soldier's acknowledgement is recorded on the voucher (<see cref="AcknowledgeAsync"/>, <c>ret.acknowledge</c>).</item>
/// <item>Quartermaster records the account entry: the RETURN documents are posted by the system and the request is closed
///   (<see cref="AccountAsync"/>, <c>ret.account</c>), after which the item shows as back in the Kote.</item>
/// </list>
/// Stock moves only through the ordinary RETURN document and the posting engine, so W1 closure and every ledger rule keep working.
/// The request header and lines are schema as approved (tables <c>dmd_return_request</c> and <c>dmd_return_line</c>).
/// </summary>
public sealed class ReturnRequestService(
    IReturnData data,
    ITransactionData transactions,
    IInventoryData inventory,
    IPersonnelData personnel,
    IOrganizationData organization,
    IAdministrationReader administration,
    IReturnAccessGate gate,
    IAccessControl access,
    IRecordNumbers numbers,
    DocumentService documents,
    PostingEngine engine,
    MaintenanceService maintenance,
    SystemActor systemActor,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    /// <summary>The lookup list the reason must come from (seeded with the occasions named in the workflow).</summary>
    public const string ReasonListCode = LookupLists.ReturnReason;

    private const string ConditionDefectCode = "DEFECT_REPORTED";

    // ---- step 1: raise -----------------------------------------------------------------------------------------------------

    public Task<ReturnRequestCreated> CreateAsync(CreateReturnRequest command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(command.Lines);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await gate.DemandRaiseAsync(command.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Found(await organization.FindUnitAsync(command.UnitId, ct).ConfigureAwait(false), "Unit", command.UnitId);
                var person = Guard.Found(await personnel.FindPersonAsync(command.PersonId, ct).ConfigureAwait(false), "Person", command.PersonId);

                // The soldier's current unit (derived from the open posting) must be the request's unit or one beneath it.
                var postedIn = await personnel.GetCurrentUnitIdAsync(person.Id, ct).ConfigureAwait(false);
                var belongs = postedIn is { } posted
                    && (posted == command.UnitId || (await organization.GetAncestorIdsAsync(posted, ct).ConfigureAwait(false)).Contains(command.UnitId));
                ReturnRequestRules.RequireSameUnit(command.UnitId, belongs ? command.UnitId : postedIn ?? Guid.Empty);

                Guard.Rule(
                    command.ReasonValueId != Guid.Empty
                        && await administration.IsActiveLookupValueAsync(command.ReasonValueId, ReasonListCode, ct).ConfigureAwait(false),
                    "ret.request.reason_invalid",
                    $"The return reason must be an active value of the {ReasonListCode} list.");

                var facts = new List<ReturnLineFacts>();
                foreach (var input in command.Lines)
                {
                    facts.Add(await BuildFactsAsync(input, person.Id, ct).ConfigureAwait(false));
                }

                ReturnRequestRules.ValidateNewRequest(command.UnitId, person.Id, command.ReasonValueId, facts);
                var ids = facts.Select(f => f.IssueLineId).ToList();
                ReturnRequestRules.RequireNoOpenDuplicate(ids, await data.GetIssueLinesWithOpenReturnAsync(ids, ct).ConfigureAwait(false));

                var now = clock.UtcNow;
                var local = await administration.ToLocalDateAsync(now, ct).ConfigureAwait(false);
                var request = new ReturnRequest
                {
                    ReturnNumber = await numbers.NextAsync(RecordSeries.ReturnRequest, local.Year, ct).ConfigureAwait(false),
                    UnitId = command.UnitId,
                    PersonId = person.Id,
                    ReasonValueId = command.ReasonValueId,
                    ReasonReference = Guard.Optional(command.ReasonReference),
                    RequestedByUserId = user,
                    RequestedAt = now,
                    Remarks = Guard.Optional(command.Remarks),
                };
                data.Add(request);
                foreach (var fact in facts)
                {
                    data.Add(new ReturnLine { RequestId = request.Id, IssueLineId = fact.IssueLineId, ExpectedQuantity = fact.ExpectedQuantity });
                }

                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new ReturnRequestCreated(request.Id, request.ReturnNumber);
            },
            cancellationToken);
    }

    /// <summary>The Company Havildar withdraws a request nothing has been brought for. Conservative: only while REQUESTED (cancelling after the soldier presented is not a decided policy).</summary>
    public Task<ReturnStepResult> CancelAsync(CancelReturnRequest command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var request = RequireRequest(await data.FindRequestAsync(command.RequestId, ct).ConfigureAwait(false));
                await gate.DemandRaiseAsync(request.UnitId, ct).ConfigureAwait(false);
                await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var reason = Guard.Required(command.Reason, "Reason");
                ReturnRequestRules.RequireRequestMove(request.StatusCode, ReturnRequestStatuses.Cancelled);
                foreach (var line in await data.FindLinesForUpdateAsync(request.Id, ct).ConfigureAwait(false))
                {
                    ReturnRequestRules.RequireLineMove(line.LineStatusCode, ReturnLineStatuses.Cancelled);
                    line.LineStatusCode = ReturnLineStatuses.Cancelled;
                }

                request.StatusCode = ReturnRequestStatuses.Cancelled;
                request.CancelReason = reason;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new ReturnStepResult(request.Id, request.StatusCode);
            },
            cancellationToken);
    }

    // ---- special case: the soldier is gone -----------------------------------------------------------------------------------

    /// <summary>
    /// The soldier has been posted out or discharged and never brought the items: the Kote JCO closes the request as UNRETURNED with a
    /// reason and a W7 missing-item discrepancy is opened for every item. Only a request nothing was received on can be marked. The
    /// items stay outstanding on the soldier, so the clearance certificate stays blocked until W7 recovery. RULE ASSUMED, pending the authority.
    /// </summary>
    public Task<ReturnUnreturned> MarkUnreturnedAsync(MarkReturnUnreturned command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var request = RequireRequest(await data.FindRequestAsync(command.RequestId, ct).ConfigureAwait(false));
                await gate.DemandVerifyAsync(request.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var reason = Guard.Required(command.Reason, "Reason");
                ReturnRequestRules.RequireRequestMove(request.StatusCode, ReturnRequestStatuses.Unreturned);
                var lines = await data.FindLinesForUpdateAsync(request.Id, ct).ConfigureAwait(false);
                Guard.Rule(lines.All(l => l.LineStatusCode == ReturnLineStatuses.Expected), "ret.unreturned.partly_received", "Items have already been received on this request; report the rest as missing instead.");
                var numbers = new List<string>();
                foreach (var line in lines)
                {
                    var discrepancy = await OpenDiscrepancyAsync(request, line, DiscrepancyTypes.MissingItem, -line.ExpectedQuantity, $"Not returned, soldier gone: {reason}", user, ct).ConfigureAwait(false);
                    numbers.Add(discrepancy.DiscrepancyNumber);
                    ReturnRequestRules.RequireLineMove(line.LineStatusCode, ReturnLineStatuses.Cancelled);
                    line.LineStatusCode = ReturnLineStatuses.Cancelled;
                }

                request.StatusCode = ReturnRequestStatuses.Unreturned;
                request.CancelReason = reason;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new ReturnUnreturned(request.Id, request.StatusCode, numbers);
            },
            cancellationToken);
    }

    // ---- step 2: the soldier brings the items --------------------------------------------------------------------------------

    /// <summary>
    /// The soldier has put the items on the counter: the whole request moves REQUESTED to PRESENTED and PresentedAt is stored. The
    /// schema keeps no presenter column, so who recorded it is only in the audit trail. Partial presentation is refused.
    /// </summary>
    public Task<ReturnPresented> PresentAsync(PresentReturn command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var request = await data.FindRequestAsync(command.RequestId, ct).ConfigureAwait(false);
                if (request is null)
                {
                    ReturnReceivingRules.ValidatePresentation(null, [], []); // unknown request: the rule gives the code
                }

                await gate.DemandPresentAsync(request!.UnitId, ct).ConfigureAwait(false);
                await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var lines = await data.FindLinesForUpdateAsync(request.Id, ct).ConfigureAwait(false);
                var states = await StatesAsync(lines, ct).ConfigureAwait(false);
                var ids = command.LineIds ?? [.. lines.Where(l => l.LineStatusCode == ReturnLineStatuses.Expected).Select(l => l.Id)];
                ReturnReceivingRules.ValidatePresentation(new ReturnRequestState(request.Id, request.StatusCode, request.UnitId), states, ids);

                ReturnRequestRules.RequireRequestMove(request.StatusCode, ReturnRequestStatuses.Presented);
                request.StatusCode = ReturnRequestStatuses.Presented;
                request.PresentedAt = clock.UtcNow;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new ReturnPresented(request.Id, request.StatusCode, request.PresentedAt.Value);
            },
            cancellationToken);
    }

    // ---- step 3: receive and compare -----------------------------------------------------------------------------------------

    /// <summary>
    /// Receives one presented line (once): stores the quantity, the serial as on the issue record and the receiver; a smaller quantity
    /// is a partial receipt (the balance stays outstanding on the assignment). A serial or lot that is not the issued one is refused,
    /// nothing is recorded as received, and a W7 identifier-mismatch discrepancy is opened at once (in its own transaction, so the
    /// refusal does not undo it). When no line is still expected the request moves to RECEIVED and the RETURN voucher is drafted.
    /// </summary>
    public async Task<ReturnLineReceived> ReceiveAsync(ReceiveReturnLine command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        try
        {
            return await unitOfWork.ExecuteInTransactionAsync(ct => ReceiveCoreAsync(command, ct), cancellationToken).ConfigureAwait(false);
        }
        catch (BusinessRuleException ex) when (ex.Code is "ret.line.wrong_serial" or "ret.line.wrong_lot")
        {
            await RecordMismatchAsync(command, ex.Message, cancellationToken).ConfigureAwait(false);
            throw;
        }
    }

    private async Task<ReturnLineReceived> ReceiveCoreAsync(ReceiveReturnLine command, CancellationToken ct)
    {
        await gate.DemandReceiveAsync(command.ReceivingUnitId, ct).ConfigureAwait(false);
        var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
        var request = await data.FindRequestAsync(command.RequestId, ct).ConfigureAwait(false);
        var lines = request is null ? [] : await data.FindLinesForUpdateAsync(request.Id, ct).ConfigureAwait(false);
        var states = await StatesAsync(lines, ct).ConfigureAwait(false);
        var line = lines.FirstOrDefault(l => l.Id == command.LineId);

        var outstanding = 0;
        if (line is not null)
        {
            var issue = Guard.Found(await transactions.FindLineAsync(line.IssueLineId, ct).ConfigureAwait(false), "Issue line", line.IssueLineId);
            outstanding = issue.Quantity - await transactions.GetAccountedQuantityAsync(issue.Id, DocumentKinds.Return, ct).ConfigureAwait(false);
        }

        var ancestors = request is null ? [] : await organization.GetAncestorIdsAsync(request.UnitId, ct).ConfigureAwait(false);
        var decision = ReturnReceivingRules.ValidateReceipt(
            request is null ? null : new ReturnRequestState(request.Id, request.StatusCode, request.UnitId),
            states,
            new PresentedItem(command.LineId, command.Quantity, command.Serial, command.LotId),
            command.ReceivingUnitId,
            ancestors,
            outstanding);

        // One receiver column per request: a second person receiving another line would overwrite the first.
        Guard.Rule(request!.ReceivedByUserId is null || request.ReceivedByUserId == user, "ret.receive.receiver_mismatch", "The lines of one return request must be received by the same person.");
        if (command.ConditionValueId is { } condition)
        {
            await RequireConditionAsync(condition, ct).ConfigureAwait(false);
        }

        ReturnRequestRules.RequireLineMove(line!.LineStatusCode, ReturnLineStatuses.Received);
        line.LineStatusCode = ReturnLineStatuses.Received;
        line.ReceivedQuantity = decision.ReceivedQuantity;
        line.ReceivedSerialNumber = decision.ReceivedSerial;
        line.ConditionValueId = command.ConditionValueId;

        request.ReceivedByUserId = user;
        request.ReceivedAt = clock.UtcNow;
        await CompleteReceivingIfDoneAsync(request, lines, user, ct).ConfigureAwait(false);
        await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
        return new ReturnLineReceived(request.Id, line.Id, decision.ReceivedQuantity, decision.ShortBy, request.StatusCode);
    }

    /// <summary>A wrong serial or lot was presented: the attempt is refused and reported to the discrepancy register (W7) immediately.</summary>
    private Task RecordMismatchAsync(ReceiveReturnLine command, string reason, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var request = await data.FindRequestAsync(command.RequestId, ct).ConfigureAwait(false);
                var line = request is null ? null : (await data.GetLinesAsync(request.Id, ct).ConfigureAwait(false)).FirstOrDefault(l => l.Id == command.LineId);
                if (request is null || line is null)
                {
                    return 0;
                }

                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var discrepancy = await OpenDiscrepancyAsync(request, line, DiscrepancyTypes.IdentifierMismatch, 0, $"Presented serial/lot did not match the issue record. {reason}", user, ct).ConfigureAwait(false);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return discrepancy.Id == Guid.Empty ? 0 : 1;
            },
            cancellationToken);

    /// <summary>The soldier did not bring an expected item: no return is accepted for it, the line is cancelled and a W7 missing-item discrepancy is opened at once.</summary>
    public Task<ReturnMissingReported> ReportMissingAsync(ReportMissingReturn command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var request = RequireRequest(await data.FindRequestAsync(command.RequestId, ct).ConfigureAwait(false));
                await gate.DemandReceiveAsync(request.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var reason = Guard.Required(command.Reason, "Reason");
                Guard.Rule(request.StatusCode == ReturnRequestStatuses.Presented, "ret.missing.stage", "A missing item is reported while the presented items are being received.");
                Guard.Rule(request.ReceivedByUserId is null || request.ReceivedByUserId == user, "ret.receive.receiver_mismatch", "The lines of one return request must be received by the same person.");
                var lines = await data.FindLinesForUpdateAsync(request.Id, ct).ConfigureAwait(false);
                var line = Guard.Found(lines.FirstOrDefault(l => l.Id == command.LineId), "Return line", command.LineId);
                Guard.Rule(line.LineStatusCode == ReturnLineStatuses.Expected, "ret.missing.line_not_open", "Only a line that is still expected can be reported missing.");

                var discrepancy = await OpenDiscrepancyAsync(request, line, DiscrepancyTypes.MissingItem, -line.ExpectedQuantity, $"Item not brought by the soldier: {reason}", user, ct).ConfigureAwait(false);
                ReturnRequestRules.RequireLineMove(line.LineStatusCode, ReturnLineStatuses.Cancelled);
                line.LineStatusCode = ReturnLineStatuses.Cancelled;
                request.ReceivedByUserId ??= user;
                request.ReceivedAt ??= clock.UtcNow;
                await CompleteReceivingIfDoneAsync(request, lines, user, ct).ConfigureAwait(false);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new ReturnMissingReported(request.Id, line.Id, discrepancy.DiscrepancyNumber, request.StatusCode);
            },
            cancellationToken);
    }

    // ---- step 4: condition ----------------------------------------------------------------------------------------------------

    /// <summary>Sets or corrects the condition of a received line until the Kote JCO verifies. Also updates the same line on the RETURN voucher draft.</summary>
    public Task<ReturnStepResult> RecordConditionAsync(RecordReturnCondition command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var request = RequireRequest(await data.FindRequestAsync(command.RequestId, ct).ConfigureAwait(false));
                await gate.DemandConditionAsync(request.UnitId, ct).ConfigureAwait(false);
                await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(request.StatusCode == ReturnRequestStatuses.Received, "ret.condition.stage", "The condition is recorded after the items are received and before the Kote JCO verifies.");
                await RequireConditionAsync(command.ConditionValueId, ct).ConfigureAwait(false);
                var lines = await data.FindLinesForUpdateAsync(request.Id, ct).ConfigureAwait(false);
                var line = Guard.Found(lines.FirstOrDefault(l => l.Id == command.LineId), "Return line", command.LineId);
                Guard.Rule(line.LineStatusCode == ReturnLineStatuses.Received, "ret.condition.line_not_received", "Only a received line has a condition.");
                line.ConditionValueId = command.ConditionValueId;
                if (line.ReturnDocumentLineId is { } documentLineId
                    && await transactions.FindLineAsync(documentLineId, ct).ConfigureAwait(false) is { } voucherLine)
                {
                    voucherLine.ReturnConditionValueId = command.ConditionValueId;
                }

                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new ReturnStepResult(request.Id, request.StatusCode);
            },
            cancellationToken);
    }

    /// <summary>A damaged serial item: reports the defect, which stays open for the Kote NCO to take in on the Faulty item and repair desk (W4 opens the maintenance case and the repair flow there), under the caller's own maintenance permission. The defect table links a source document line only for duty returns, so source OTHER is used. The item never goes straight back to serviceable stock.</summary>
    public Task<Guid> ReportDefectAsync(ReportReturnDefect command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var request = RequireRequest(await data.FindRequestAsync(command.RequestId, ct).ConfigureAwait(false));
                await gate.DemandConditionAsync(request.UnitId, ct).ConfigureAwait(false);
                var lines = await data.FindLinesForUpdateAsync(request.Id, ct).ConfigureAwait(false);
                var line = Guard.Found(lines.FirstOrDefault(l => l.Id == command.LineId), "Return line", command.LineId);
                Guard.Rule(line.LineStatusCode is ReturnLineStatuses.Received or ReturnLineStatuses.Posted && line.ReturnDocumentLineId is not null, "ret.defect.not_received", "Only a received item can be reported to maintenance.");
                var condition = line.ConditionValueId is { } id ? await data.FindLookupValueAsync(id, ct).ConfigureAwait(false) : null;
                Guard.Rule(condition?.Code == ConditionDefectCode, "ret.defect.not_damaged", "Record the condition as defect reported before reporting the defect.");
                var issue = Guard.Found(await transactions.FindLineAsync(line.IssueLineId, ct).ConfigureAwait(false), "Issue line", line.IssueLineId);
                Guard.Rule(issue.SerializedItemId is not null, "ret.defect.not_serialized", "Only a serial item can be reported to maintenance.");
                var defectId = await maintenance.ReportDefectAsync(
                    new ReportDefect(issue.SerializedItemId!.Value, Guard.Required(command.Description, "Description"), clock.UtcNow, DefectSources.Other, null, DefectTypeValueId: command.DefectTypeValueId), ct)
                    .ConfigureAwait(false);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return defectId;
            },
            cancellationToken);
    }

    // ---- step 5: verify and countersign ---------------------------------------------------------------------------------------

    /// <summary>The Kote JCO verifies and countersigns. Never the person who received (the same rule is a database CHECK); every received line needs its condition.</summary>
    public Task<ReturnStepResult> VerifyAsync(VerifyReturn command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var request = RequireRequest(await data.FindRequestAsync(command.RequestId, ct).ConfigureAwait(false));
                await gate.DemandVerifyAsync(request.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(request.StatusCode == ReturnRequestStatuses.Received, "ret.verify.stage", "Only a request whose items have all been received can be verified.");
                ReturnRequestRules.RequireIndependentVerifier(request.ReceivedByUserId!.Value, user);
                var received = (await data.GetLinesAsync(request.Id, ct).ConfigureAwait(false)).Where(l => l.LineStatusCode == ReturnLineStatuses.Received).ToList();
                Guard.Rule(received.Count > 0, "ret.verify.nothing_received", "Nothing was received on this request.");
                Guard.Rule(received.All(l => l.ConditionValueId is not null), "ret.verify.condition_missing", "Record the condition of every received item before verifying.");

                ReturnRequestRules.RequireRequestMove(request.StatusCode, ReturnRequestStatuses.Verified);
                request.StatusCode = ReturnRequestStatuses.Verified;
                request.VerifiedByUserId = user;
                request.VerifiedAt = clock.UtcNow;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new ReturnStepResult(request.Id, request.StatusCode);
            },
            cancellationToken);
    }

    // ---- step 6: acknowledgement ---------------------------------------------------------------------------------------------

    /// <summary>Records the soldier's acknowledgement of the return on each voucher (through the ordinary document acknowledgement, with the Kote user as the recording party).</summary>
    public Task<ReturnStepResult> AcknowledgeAsync(AcknowledgeReturn command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var request = RequireRequest(await data.FindRequestAsync(command.RequestId, ct).ConfigureAwait(false));
                await gate.DemandAcknowledgeAsync(request.UnitId, ct).ConfigureAwait(false);
                await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(request.StatusCode == ReturnRequestStatuses.Verified, "ret.acknowledge.stage", "The return is acknowledged after the Kote JCO has verified it.");
                foreach (var documentId in await VoucherIdsAsync(request, ct).ConfigureAwait(false))
                {
                    await documents.AcknowledgeAsync(documentId, request.PersonId, ct).ConfigureAwait(false);
                }

                ReturnRequestRules.RequireRequestMove(request.StatusCode, ReturnRequestStatuses.Acknowledged);
                request.StatusCode = ReturnRequestStatuses.Acknowledged;
                request.SoldierAcknowledgedAt = clock.UtcNow;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new ReturnStepResult(request.Id, request.StatusCode);
            },
            cancellationToken);
    }

    // ---- steps 7 and 8: account entry and close -----------------------------------------------------------------------------

    /// <summary>
    /// The Quartermaster records the account entry. The RETURN vouchers are posted by the system (the Kote JCO's countersign and the
    /// soldier's acknowledgement are the checks; no separate approval step is in the workflow), the lines become POSTED, the item
    /// is back in the Kote (or under assessment when damaged) and the system closes the request. Ammunition stays in its own account:
    /// it needs the ammunition custodian's permission as everywhere else.
    /// </summary>
    public Task<ReturnAccounted> AccountAsync(AccountReturn command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var request = RequireRequest(await data.FindRequestAsync(command.RequestId, ct).ConfigureAwait(false));
                await gate.DemandAccountAsync(request.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(request.StatusCode == ReturnRequestStatuses.Acknowledged, "ret.account.stage", "The account entry is made after the return has been verified and acknowledged.");

                var system = await systemActor.GetUserIdAsync(ct).ConfigureAwait(false);
                var numbersPosted = new List<string>();
                foreach (var documentId in await VoucherIdsAsync(request, ct).ConfigureAwait(false))
                {
                    var document = Guard.Found(await transactions.FindDocumentAsync(documentId, ct).ConfigureAwait(false), "Document", documentId);
                    Guard.Rule(document.StatusCode == DocumentStatuses.Draft, "ret.account.not_draft", "The return voucher is no longer a draft.");
                    await RequireAmmunitionCustodianAsync(document, ct).ConfigureAwait(false);
                    await engine.ValidateAsync(document, ct).ConfigureAwait(false);
                    document.SubmittedAt = clock.UtcNow;
                    await engine.PostAsync(document, system, ct).ConfigureAwait(false);
                    numbersPosted.Add(document.DocumentNumber);
                }

                var now = clock.UtcNow;
                ReturnRequestRules.RequireRequestMove(request.StatusCode, ReturnRequestStatuses.Accounted);
                request.StatusCode = ReturnRequestStatuses.Accounted;
                request.AccountedByUserId = user;
                request.AccountedAt = now;
                ReturnRequestRules.RequireRequestMove(request.StatusCode, ReturnRequestStatuses.Closed);
                request.StatusCode = ReturnRequestStatuses.Closed;
                request.ClosedAt = now;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new ReturnAccounted(request.Id, request.StatusCode, numbersPosted);
            },
            cancellationToken);
    }

    // ---- reading -------------------------------------------------------------------------------------------------------------

    public async Task<ReturnRequestView> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var request = Guard.Found(await data.FindRequestAsync(id, cancellationToken).ConfigureAwait(false), "Return request", id);
        await gate.DemandViewAsync(request.UnitId, cancellationToken).ConfigureAwait(false);
        var lines = new List<ReturnLineView>();
        foreach (var line in await data.GetLinesAsync(id, cancellationToken).ConfigureAwait(false))
        {
            var issue = Guard.Found(await transactions.FindLineAsync(line.IssueLineId, cancellationToken).ConfigureAwait(false), "Issue line", line.IssueLineId);
            var serial = issue.SerializedItemId is { } s
                ? (await inventory.FindSerializedItemAsync(s, cancellationToken).ConfigureAwait(false))?.SerialNumber
                : null;
            var itemName = (await inventory.FindItemTypeAsync(issue.ItemTypeId, cancellationToken).ConfigureAwait(false))?.Nomenclature;
            var condition = line.ConditionValueId is { } c ? await data.FindLookupValueAsync(c, cancellationToken).ConfigureAwait(false) : null;
            Guid? documentId = null;
            string? documentNumber = null;
            if (line.ReturnDocumentLineId is { } documentLineId && await transactions.FindLineAsync(documentLineId, cancellationToken).ConfigureAwait(false) is { } voucherLine)
            {
                documentId = voucherLine.DocumentId;
                documentNumber = (await transactions.FindDocumentAsync(voucherLine.DocumentId, cancellationToken).ConfigureAwait(false))?.DocumentNumber;
            }

            lines.Add(new ReturnLineView(line.Id, line.IssueLineId, issue.ItemTypeId, issue.SerializedItemId, serial, issue.LotId,
                line.ExpectedQuantity, line.ReceivedQuantity, line.LineStatusCode, itemName, line.ReceivedSerialNumber,
                line.ConditionValueId, condition?.Name, documentId, documentNumber));
        }

        var person = await personnel.FindPersonAsync(request.PersonId, cancellationToken).ConfigureAwait(false);
        var reason = await data.FindLookupValueAsync(request.ReasonValueId, cancellationToken).ConfigureAwait(false);
        return new ReturnRequestView(request.Id, request.ReturnNumber, request.UnitId, request.PersonId, request.ReasonValueId, request.ReasonReference,
            request.StatusCode, request.RequestedByUserId, request.RequestedAt, request.Remarks, lines,
            request.PresentedAt, request.ReceivedByUserId, request.ReceivedAt, request.VerifiedByUserId, request.VerifiedAt, request.SoldierAcknowledgedAt,
            request.AccountedByUserId, request.AccountedAt, request.ClosedAt, request.CancelReason, person?.FullName, reason?.Name);
    }

    /// <summary>The soldiers' assignments the Company Havildar can raise a return for: posted in the unit or below, not filed under it (assignments belong to the issuing unit).</summary>
    public async Task<IReadOnlyList<ReturnableAssignment>> ReturnableAssignmentsAsync(Guid unitId, CancellationToken cancellationToken)
    {
        Guard.Rule(unitId != Guid.Empty, "ret.request.unit_required", "The unit is required.");
        await gate.DemandRaiseAsync(unitId, cancellationToken).ConfigureAwait(false);
        return await data.GetReturnableAssignmentsAsync(unitId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The issued lines of one such assignment with what is still to be returned. Allowed for whoever may raise a return for the soldier's unit.</summary>
    public async Task<IReadOnlyList<ReturnableLine>> ReturnableLinesAsync(Guid assignmentId, CancellationToken cancellationToken)
    {
        var maybe = await data.GetAssignmentIssueLinesAsync(assignmentId, cancellationToken).ConfigureAwait(false);
        Guard.Rule(maybe is not null, "ret.assignment.unknown", "The assignment was not found.");
        var found = maybe!.Value;
        Guard.Rule(found.PersonId is not null, "ret.assignment.no_person", "A return is for one soldier; this assignment is not an individual one.");
        var personId = found.PersonId!.Value;
        var postedIn = await personnel.GetCurrentUnitIdAsync(personId, cancellationToken).ConfigureAwait(false);
        Guard.Rule(postedIn is not null, "ret.clearance.not_posted", "The soldier has no current posting.");
        await gate.DemandRaiseAsync(postedIn!.Value, cancellationToken).ConfigureAwait(false);
        var result = new List<ReturnableLine>();
        foreach (var line in found.Lines.OrderBy(l => l.LineNo))
        {
            var returned = await transactions.GetAccountedQuantityAsync(line.Id, DocumentKinds.Return, cancellationToken).ConfigureAwait(false);
            var serial = line.SerializedItemId is { } sid ? (await inventory.FindSerializedItemAsync(sid, cancellationToken).ConfigureAwait(false))?.SerialNumber : null;
            result.Add(new ReturnableLine(line.Id, line.LineNo, line.ItemTypeId, line.SerializedItemId, line.LotId, line.Quantity, returned, serial));
        }

        return result;
    }

    public async Task<IReadOnlyList<ReturnRequestSummary>> ListAsync(ReturnRequestFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        Guard.Rule(filter.UnitId != Guid.Empty, "ret.request.unit_required", "The unit is required.");
        Guard.Rule(filter.StatusCode is null || ReturnRequestStatuses.All.Contains(filter.StatusCode), "ret.request.status_invalid", "The status is not a return request status.");
        await gate.DemandViewAsync(filter.UnitId, cancellationToken).ConfigureAwait(false);
        return await data.ListAsync(filter, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Step 8: what the soldier still holds. Cleared only when nothing issued to the soldier is outstanding (a return that is still in
    /// progress or only partly received leaves its balance outstanding, so no certificate is available while any item is out).
    /// </summary>
    public async Task<ClearanceStatus> ClearanceAsync(Guid personId, CancellationToken cancellationToken)
    {
        var person = Guard.Found(await personnel.FindPersonAsync(personId, cancellationToken).ConfigureAwait(false), "Person", personId);
        var postedIn = await personnel.GetCurrentUnitIdAsync(personId, cancellationToken).ConfigureAwait(false);
        Guard.Rule(postedIn is not null, "ret.clearance.not_posted", "The soldier has no current posting.");
        var unitId = postedIn!.Value;
        await gate.DemandViewAsync(unitId, cancellationToken).ConfigureAwait(false);

        var open = (await data.GetOpenRequestsOfPersonAsync(personId, cancellationToken).ConfigureAwait(false)).ToDictionary(r => r.Id);
        var inProgress = new Dictionary<Guid, string>();
        foreach (var request in open.Values)
        {
            foreach (var line in await data.GetLinesAsync(request.Id, cancellationToken).ConfigureAwait(false))
            {
                if (ReturnLineStatuses.IsOpen(line.LineStatusCode))
                {
                    inProgress[line.IssueLineId] = request.ReturnNumber;
                }
            }
        }

        var outstanding = new List<OutstandingItem>();
        foreach (var line in await data.GetIssueLinesOfPersonAsync(personId, cancellationToken).ConfigureAwait(false))
        {
            if (await transactions.IsReversedAsync(line.DocumentId, cancellationToken).ConfigureAwait(false))
            {
                continue;
            }

            var held = line.Quantity - await transactions.GetAccountedQuantityAsync(line.Id, DocumentKinds.Return, cancellationToken).ConfigureAwait(false);
            if (held <= 0)
            {
                continue;
            }

            var serial = line.SerializedItemId is { } s ? (await inventory.FindSerializedItemAsync(s, cancellationToken).ConfigureAwait(false))?.SerialNumber : null;
            var name = (await inventory.FindItemTypeAsync(line.ItemTypeId, cancellationToken).ConfigureAwait(false))?.Nomenclature ?? "Item";
            outstanding.Add(new OutstandingItem("ISSUED", name, serial, held, inProgress.TryGetValue(line.Id, out var number) ? $"Return {number} in progress" : "Not returned"));
        }

        foreach (var duty in await data.GetDutyLinesHeldByPersonAsync(personId, cancellationToken).ConfigureAwait(false))
        {
            var dutyName = (await inventory.FindItemTypeAsync(duty.ItemTypeId, cancellationToken).ConfigureAwait(false))?.Nomenclature ?? "Item";
            var dutySerial = duty.SerializedItemId is { } did ? (await inventory.FindSerializedItemAsync(did, cancellationToken).ConfigureAwait(false))?.SerialNumber : null;
            outstanding.Add(new OutstandingItem("DUTY", dutyName, dutySerial, Math.Max(1, duty.Quantity - duty.ReturnedQuantity), "Out on a daily duty issue"));
        }

        foreach (var gap in await data.GetOpenDiscrepanciesOfPersonAsync(personId, cancellationToken).ConfigureAwait(false))
        {
            var itemName = (await inventory.FindItemTypeAsync(gap.ItemTypeId, cancellationToken).ConfigureAwait(false))?.Nomenclature ?? "Item";
            var gapSerial = gap.SerializedItemId is { } sid ? (await inventory.FindSerializedItemAsync(sid, cancellationToken).ConfigureAwait(false))?.SerialNumber : null;
            outstanding.Add(new OutstandingItem("DISCREPANCY", itemName, gapSerial, Math.Max(1, Math.Abs(gap.QuantityDifference)), $"Open discrepancy {gap.DiscrepancyNumber}"));
        }

        return new ClearanceStatus(person.Id, person.FullName, outstanding.Count == 0, outstanding, clock.UtcNow);
    }

    // ---- helpers ---------------------------------------------------------------------------------------------------------------

    private static ReturnRequest RequireRequest(ReturnRequest? request)
    {
        Guard.Rule(request is not null, "ret.request.not_found", "The return request does not exist.");
        return request!;
    }

    private async Task RequireConditionAsync(Guid conditionValueId, CancellationToken ct) =>
        Guard.Rule(
            conditionValueId != Guid.Empty && await administration.IsActiveLookupValueAsync(conditionValueId, LookupLists.ReturnCondition, ct).ConfigureAwait(false),
            "ret.condition.invalid",
            "The condition must be an active value of the return condition list.");

    /// <summary>
    /// When no line is still expected, the request is RECEIVED and the RETURN voucher(s) are drafted for what was actually received. If
    /// nothing at all was received (every line reported missing) the request ends CANCELLED with the reason recorded.
    /// </summary>
    private async Task CompleteReceivingIfDoneAsync(ReturnRequest request, IReadOnlyList<ReturnLine> lines, Guid user, CancellationToken ct)
    {
        if (lines.Any(l => l.LineStatusCode == ReturnLineStatuses.Expected))
        {
            return;
        }

        var received = lines.Where(l => l.LineStatusCode == ReturnLineStatuses.Received).ToList();
        if (received.Count == 0)
        {
            request.StatusCode = ReturnRequestStatuses.Cancelled;
            request.CancelReason = "Nothing was brought: every item was reported missing (discrepancies opened).";
            return;
        }

        ReturnRequestRules.RequireRequestMove(request.StatusCode, ReturnRequestStatuses.Received);
        request.StatusCode = ReturnRequestStatuses.Received;
        await DraftVouchersAsync(request, received, user, ct).ConfigureAwait(false);
    }

    /// <summary>One RETURN draft per issue document (and per ammunition account, when kept separate), citing the original issue, with the quantities actually received.</summary>
    private async Task DraftVouchersAsync(ReturnRequest request, IReadOnlyList<ReturnLine> received, Guid user, CancellationToken ct)
    {
        var separate = await administration.GetBooleanAsync(SettingKeys.SeparateAmmunitionAccount, true, ct).ConfigureAwait(false);
        var plan = new List<ReturnPlanLine>();
        var issueLines = new Dictionary<Guid, DocumentLine>();
        foreach (var line in received)
        {
            var issue = Guard.Found(await transactions.FindLineAsync(line.IssueLineId, ct).ConfigureAwait(false), "Issue line", line.IssueLineId);
            issueLines[line.IssueLineId] = issue;
            var type = Guard.Found(await inventory.FindItemTypeAsync(issue.ItemTypeId, ct).ConfigureAwait(false), "Item type", issue.ItemTypeId);
            plan.Add(new ReturnPlanLine(issue.Id, issue.DocumentId, type.IsAmmunition));
        }

        foreach (var planned in ReturnDocumentPlanner.Plan(plan, separate))
        {
            var issueDocument = Guard.Found(await transactions.FindDocumentAsync(planned.IssueDocumentId, ct).ConfigureAwait(false), "Issue document", planned.IssueDocumentId);
            var byIssueLine = received.ToDictionary(l => l.IssueLineId);
            var inputs = planned.IssueLineIds.Select(id =>
            {
                var line = byIssueLine[id];
                var issue = issueLines[id];
                return new DocumentLineInput(issue.ItemTypeId, line.ReceivedQuantity, issue.SerializedItemId, issue.LotId, PersonId: request.PersonId,
                    RelatedLineId: issue.Id, ReturnConditionValueId: line.ConditionValueId);
            }).ToList();

            var draft = await documents.CreateDraftAsync(
                new CreateDocument(DocumentKinds.Return, issueDocument.UnitId, clock.UtcNow, inputs, SourceReference: issueDocument.DocumentNumber,
                    AuthorityReference: issueDocument.AuthorityReference ?? issueDocument.DocumentNumber, Remarks: $"Return {request.ReturnNumber} against {issueDocument.DocumentNumber}"),
                user, ct).ConfigureAwait(false);
            await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
            var draftLines = await transactions.GetLinesAsync(draft.Id, ct).ConfigureAwait(false);
            foreach (var line in received.Where(l => planned.IssueLineIds.Contains(l.IssueLineId)))
            {
                line.ReturnDocumentLineId = draftLines.Single(d => d.RelatedLineId == line.IssueLineId).Id;
            }
        }
    }

    /// <summary>The RETURN documents of a request, in a stable order.</summary>
    private async Task<IReadOnlyList<Guid>> VoucherIdsAsync(ReturnRequest request, CancellationToken ct)
    {
        var ids = new List<Guid>();
        foreach (var line in await data.GetLinesAsync(request.Id, ct).ConfigureAwait(false))
        {
            if (line.LineStatusCode == ReturnLineStatuses.Received && line.ReturnDocumentLineId is { } documentLineId)
            {
                var voucherLine = Guard.Found(await transactions.FindLineAsync(documentLineId, ct).ConfigureAwait(false), "Return voucher line", documentLineId);
                if (!ids.Contains(voucherLine.DocumentId))
                {
                    ids.Add(voucherLine.DocumentId);
                }
            }
        }

        return ids;
    }

    private async Task RequireAmmunitionCustodianAsync(TransactionDocument document, CancellationToken ct)
    {
        if (!await administration.GetBooleanAsync(SettingKeys.SeparateAmmunitionAccount, true, ct).ConfigureAwait(false))
        {
            return;
        }

        foreach (var line in await transactions.GetLinesAsync(document.Id, ct).ConfigureAwait(false))
        {
            if ((await inventory.FindItemTypeAsync(line.ItemTypeId, ct).ConfigureAwait(false))?.IsAmmunition == true)
            {
                await access.DemandAsync(PermissionCatalog.AmmunitionAccount, document.UnitId, ct).ConfigureAwait(false);
                return;
            }
        }
    }

    /// <summary>Opens a W7 discrepancy for the item of a return line. The discrepancy table allows only a source document line for duty returns, so the link to this request is in the note.</summary>
    private async Task<Discrepancy> OpenDiscrepancyAsync(ReturnRequest request, ReturnLine line, string type, int quantityDifference, string note, Guid user, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var local = await administration.ToLocalDateAsync(now, ct).ConfigureAwait(false);
        var issue = Guard.Found(await transactions.FindLineAsync(line.IssueLineId, ct).ConfigureAwait(false), "Issue line", line.IssueLineId);
        var issueDocument = Guard.Found(await transactions.FindDocumentAsync(issue.DocumentId, ct).ConfigureAwait(false), "Issue document", issue.DocumentId);
        var discrepancy = new Discrepancy
        {
            DiscrepancyNumber = await numbers.NextAsync(RecordSeries.Discrepancy, local.Year, ct).ConfigureAwait(false),
            DiscrepancyTypeCode = type,
            UnitId = request.UnitId,
            StoreId = issueDocument.FromStoreId,
            ItemTypeId = issue.ItemTypeId,
            SerializedItemId = issue.SerializedItemId,
            LotId = issue.LotId,
            QuantityDifference = quantityDifference,
            SourceCode = DiscrepancySources.Other,
            ResponsiblePersonId = request.PersonId,
            DetectedAt = now,
            RecordedByUserId = user,
        };
        data.Add(discrepancy);
        data.Add(new DiscrepancyNote { DiscrepancyId = discrepancy.Id, NotedAt = now, NoteText = $"Return {request.ReturnNumber}: {note}", RecordedByUserId = user });
        return discrepancy;
    }

    private async Task<ReturnLineFacts> BuildFactsAsync(NewReturnLine input, Guid personId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        var line = Guard.Found(await transactions.FindLineAsync(input.IssueLineId, ct).ConfigureAwait(false), "Issue line", input.IssueLineId);
        var document = Guard.Found(await transactions.FindDocumentAsync(line.DocumentId, ct).ConfigureAwait(false), "Issue document", line.DocumentId);
        Guard.Rule(
            document.DocumentKindCode == DocumentKinds.Issue && document.StatusCode == DocumentStatuses.Posted
                && !await transactions.IsReversedAsync(document.Id, ct).ConfigureAwait(false),
            "ret.line.not_posted_issue",
            "The line must belong to a posted, unreversed ISSUE document.");
        Guard.Rule(line.PersonId == personId, "ret.line.not_holder", "The item was not issued to this soldier.");

        var outstanding = line.Quantity - await transactions.GetAccountedQuantityAsync(line.Id, DocumentKinds.Return, ct).ConfigureAwait(false);
        Guard.Rule(outstanding > 0, "ret.line.nothing_outstanding", "Nothing is outstanding on this issue line.");
        var quantity = input.Quantity ?? outstanding;
        ReturnRequestRules.RequireWithinOutstanding(quantity, outstanding);

        var serial = line.SerializedItemId is { } s
            ? Guard.Found(await inventory.FindSerializedItemAsync(s, ct).ConfigureAwait(false), "Serialized item", s).SerialNumber
            : null;
        return new ReturnLineFacts(line.Id, line.ItemTypeId, serial, line.LotId, quantity, 0, null);
    }

    private async Task<List<ReturnLineState>> StatesAsync(IReadOnlyList<ReturnLine> lines, CancellationToken ct)
    {
        var states = new List<ReturnLineState>();
        foreach (var line in lines)
        {
            var issue = Guard.Found(await transactions.FindLineAsync(line.IssueLineId, ct).ConfigureAwait(false), "Issue line", line.IssueLineId);
            var serial = issue.SerializedItemId is { } s
                ? Guard.Found(await inventory.FindSerializedItemAsync(s, ct).ConfigureAwait(false), "Serialized item", s).SerialNumber
                : null;
            states.Add(new ReturnLineState(line.Id, line.LineStatusCode,
                new ReturnLineFacts(line.IssueLineId, issue.ItemTypeId, serial, issue.LotId, line.ExpectedQuantity, line.ReceivedQuantity, line.ReceivedSerialNumber)));
        }

        return states;
    }
}
