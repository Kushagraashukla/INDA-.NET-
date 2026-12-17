using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Inventory;
using Inventory.Application.Modules.Organization;
using Inventory.Application.Modules.Personnel;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Demands;
using Inventory.Domain.Modules.Transactions;

namespace Inventory.Application.Modules.Demands;

/// <summary>
/// W3 return request: creation, retrieval and listing. ENGINEERING DRAFT on an unapproved schema (T1-P1 pending); it takes no custody
/// or stock decision and posts nothing. Stock moves only through the existing RETURN documents, which this service never creates.
/// Verification, acknowledgement, accounting, cancellation and posting are NOT implemented: their rules are pending authority
/// decisions. Access goes through <see cref="IReturnAccessGate"/>, which refuses everyone until the permissions are approved.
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
    IUnitOfWork unitOfWork,
    IClock clock)
{
    /// <summary>The lookup list the reason must come from. It is NOT seeded: its values are pending (D7), so until the authority confirms them no request can be created.</summary>
    public const string ReasonListCode = "RETURN_REASON";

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
                    $"The return reason must be an active value of the {ReasonListCode} list. The list and its values are not configured until the authority confirms them.");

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

    /// <summary>
    /// Receives one presented line (once). Stores the quantity, the serial as on the issue record and the receiver; a smaller quantity
    /// is a partial receipt and its shortfall is only reported, never followed up (D2 pending). When no line is still expected the
    /// request moves to RECEIVED. The schema has one receiver per request, so every line of a request must be received by the same user.
    /// A received lot is checked but not stored (no column). Verification is not implemented.
    /// </summary>
    public Task<ReturnLineReceived> ReceiveAsync(ReceiveReturnLine command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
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

                ReturnRequestRules.RequireLineMove(line!.LineStatusCode, ReturnLineStatuses.Received);
                line.LineStatusCode = ReturnLineStatuses.Received;
                line.ReceivedQuantity = decision.ReceivedQuantity;
                line.ReceivedSerialNumber = decision.ReceivedSerial;

                var now = clock.UtcNow;
                request.ReceivedByUserId = user;
                request.ReceivedAt = now;
                if (!lines.Any(l => l.LineStatusCode == ReturnLineStatuses.Expected))
                {
                    ReturnRequestRules.RequireRequestMove(request.StatusCode, ReturnRequestStatuses.Received);
                    request.StatusCode = ReturnRequestStatuses.Received;
                }

                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new ReturnLineReceived(request.Id, line.Id, decision.ReceivedQuantity, decision.ShortBy, request.StatusCode);
            },
            cancellationToken);
    }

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
            lines.Add(new ReturnLineView(line.Id, line.IssueLineId, issue.ItemTypeId, issue.SerializedItemId, serial, issue.LotId,
                line.ExpectedQuantity, line.ReceivedQuantity, line.LineStatusCode));
        }

        return new ReturnRequestView(request.Id, request.ReturnNumber, request.UnitId, request.PersonId, request.ReasonValueId, request.ReasonReference,
            request.StatusCode, request.RequestedByUserId, request.RequestedAt, request.Remarks, lines,
            request.PresentedAt, request.ReceivedByUserId, request.ReceivedAt);
    }

    public async Task<IReadOnlyList<ReturnRequestSummary>> ListAsync(ReturnRequestFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        Guard.Rule(filter.UnitId != Guid.Empty, "ret.request.unit_required", "The unit is required.");
        Guard.Rule(filter.StatusCode is null || ReturnRequestStatuses.All.Contains(filter.StatusCode), "ret.request.status_invalid", "The status is not a return request status.");
        await gate.DemandViewAsync(filter.UnitId, cancellationToken).ConfigureAwait(false);
        return await data.ListAsync(filter, cancellationToken).ConfigureAwait(false);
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
