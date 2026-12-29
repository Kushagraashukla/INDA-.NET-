using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Identity;
using Inventory.Application.Modules.Inventory;
using Inventory.Application.Modules.Organization;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Demands;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Reconciliation;
using Inventory.Domain.Modules.Transactions;

namespace Inventory.Application.Modules.Demands;

/// <summary>
/// W6 transfer (inter-unit, to company, temporary custody). The six steps, each by its own role and refused for anyone else:
/// <list type="number">
/// <item>Quartermaster raises the request with the authority reference, the destination and the carrier (<c>trf.raise</c>).</item>
/// <item>The CO approves or rejects it, never the person who raised it (<c>trf.approve</c>).</item>
/// <item>Kote NCO prepares the dispatch voucher by serial (<c>trf.prepare</c>); the Kote JCO verifies it, never the preparer (<c>trf.verify</c>).</item>
/// <item>The carrier takes custody and signs: the dispatch is posted and the items are IN TRANSIT (recorded by the Kote NCO).</item>
/// <item>The consignee receives and returns the signed acknowledgement (<c>trf.receive</c>): TRANSFERRED. If the items come back, RETURNED TO KOTE (dispatch reversed);
///   if they never arrive, LOST IN TRANSIT and a W7 discrepancy is opened for every item.</item>
/// <item>Quartermaster updates the primary account entry only once the acknowledgement is in (<c>trf.account</c>); the request is closed.</item>
/// </list>
/// Stock moves only through the ordinary TRANSFER (dispatch) and RECEIPT documents and the posting engine. The request header and lines are the tables
/// <c>dmd_transfer_request</c> and <c>dmd_transfer_line</c>.
/// </summary>
public sealed class TransferService(
    ITransferData data,
    ITransactionData transactions,
    IInventoryData inventory,
    IOrganizationData organization,
    IAdministrationReader administration,
    ITransferAccessGate gate,
    IAccessControl access,
    IRecordNumbers numbers,
    DocumentService documents,
    PostingEngine engine,
    SystemActor systemActor,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    // ---- step 1: raise -----------------------------------------------------------------------------------------------------

    public Task<TransferRequestCreated> CreateAsync(CreateTransferRequest command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(command.Lines);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var from = Guard.Found(await organization.FindStoreAsync(command.FromStoreId, ct).ConfigureAwait(false), "Store", command.FromStoreId);
                var to = Guard.Found(await organization.FindStoreAsync(command.ToStoreId, ct).ConfigureAwait(false), "Store", command.ToStoreId);
                await gate.DemandRaiseAsync(from.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var now = clock.UtcNow;
                var local = await administration.ToLocalDateAsync(now, ct).ConfigureAwait(false);
                TransferRules.ValidateNew(command.FromStoreId, command.ToStoreId, command.AuthorityReference, command.CarrierName, command.IsTemporary, command.ExpectedReturnOn, local, command.Lines.Count);

                if (command.ReturnsRequestId is { } returning)
                {
                    var original = Guard.Found(await data.FindRequestAsync(returning, ct).ConfigureAwait(false), "Transfer request", returning);
                    Guard.Rule(
                        original.IsTemporary && original.StatusCode is TransferRequestStatuses.Transferred or TransferRequestStatuses.Closed && original.BroughtBackAt is null,
                        "trf.request.not_returnable",
                        "Only a temporary transfer that has arrived and is not yet back can be brought back.");
                    Guard.Rule(original.ToStoreId == command.FromStoreId && original.FromStoreId == command.ToStoreId, "trf.request.return_stores", "A transfer that brings items back runs between the same two stores in the opposite direction.");
                }

                var request = new TransferRequest
                {
                    TransferNumber = await numbers.NextAsync(RecordSeries.TransferRequest, local.Year, ct).ConfigureAwait(false),
                    UnitId = from.UnitId,
                    FromStoreId = from.Id,
                    ToStoreId = to.Id,
                    AuthorityReference = command.AuthorityReference.Trim(),
                    CarrierName = command.CarrierName.Trim(),
                    IsTemporary = command.IsTemporary,
                    ExpectedReturnOn = command.ExpectedReturnOn,
                    RequestedByUserId = user,
                    RequestedAt = now,
                    Remarks = Guard.Optional(command.Remarks),
                    ReturnsRequestId = command.ReturnsRequestId,
                };
                data.Add(request);
                await RequireSeparateAmmunitionAccountAsync(command.Lines.Select(l => l.ItemTypeId), ct).ConfigureAwait(false);
                var lineNo = 0;
                foreach (var input in command.Lines)
                {
                    Guard.Rule(input.Quantity > 0, "trf.request.quantity", "Every quantity must be at least 1.");
                    var type = Guard.Found(await inventory.FindItemTypeAsync(input.ItemTypeId, ct).ConfigureAwait(false), "Item type", input.ItemTypeId);
                    if (type.IsSerialized)
                    {
                        for (var i = 0; i < input.Quantity; i++)
                        {
                            data.Add(new TransferLine { RequestId = request.Id, LineNo = ++lineNo, ItemTypeId = type.Id, Quantity = 1 });
                        }
                    }
                    else
                    {
                        data.Add(new TransferLine { RequestId = request.Id, LineNo = ++lineNo, ItemTypeId = type.Id, Quantity = input.Quantity });
                    }
                }

                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new TransferRequestCreated(request.Id, request.TransferNumber);
            },
            cancellationToken);
    }

    // ---- step 2: the CO decides --------------------------------------------------------------------------------------------

    public Task<TransferStepResult> DecideAsync(DecideTransfer command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var request = Require(await data.FindRequestAsync(command.RequestId, ct).ConfigureAwait(false));
                await gate.DemandApproveAsync(request.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                TransferRules.RequireApproverIsNotRaiser(user, request.RequestedByUserId);
                var target = command.Approve ? TransferRequestStatuses.Approved : TransferRequestStatuses.Rejected;
                TransferRules.RequireMove(request.StatusCode, target);
                if (!command.Approve)
                {
                    request.StatusReason = Guard.Required(command.Reason, "Reason");
                }

                request.StatusCode = target;
                request.ApprovedByUserId = user;
                request.ApprovedAt = clock.UtcNow;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new TransferStepResult(request.Id, request.StatusCode);
            },
            cancellationToken);
    }

    // ---- step 3: dispatch voucher by serial, then verified -----------------------------------------------------------------

    public Task<TransferStepResult> PrepareAsync(PrepareTransfer command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(command.Choices);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var request = Require(await data.FindRequestAsync(command.RequestId, ct).ConfigureAwait(false));
                await gate.DemandPrepareAsync(request.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                TransferRules.RequireMove(request.StatusCode, TransferRequestStatuses.Prepared);
                var lines = await data.FindLinesForUpdateAsync(request.Id, ct).ConfigureAwait(false);
                if (await HasAmmunitionAsync(lines.Select(l => l.ItemTypeId), ct).ConfigureAwait(false)
                    && await administration.GetBooleanAsync(SettingKeys.SeparateAmmunitionAccount, true, ct).ConfigureAwait(false))
                {
                    await access.DemandAsync(PermissionCatalog.AmmunitionAccount, request.UnitId, ct).ConfigureAwait(false);
                }

                var chosen = command.Choices.GroupBy(c => c.LineId).ToDictionary(g => g.Key, g => g.First());
                Guard.Rule(
                    chosen.Count == command.Choices.Count && chosen.Count == lines.Count && lines.All(l => chosen.ContainsKey(l.Id)),
                    "trf.prepare.lines",
                    "Choose a serial or lot for every line of the request, once each.");

                var usedSerials = new HashSet<Guid>();
                var inputs = new List<DocumentLineInput>();
                foreach (var line in lines.OrderBy(l => l.LineNo))
                {
                    var choice = chosen[line.Id];
                    var type = Guard.Found(await inventory.FindItemTypeAsync(line.ItemTypeId, ct).ConfigureAwait(false), "Item type", line.ItemTypeId);
                    if (type.IsSerialized)
                    {
                        var serialId = choice.SerializedItemId;
                        Guard.Rule(serialId is not null && usedSerials.Add(serialId.Value), "trf.prepare.serial", "Choose a different serial for every serialized item.");
                        var available = await data.ListAvailableSerialsAsync(request.FromStoreId, line.ItemTypeId, request.Id, ct).ConfigureAwait(false);
                        Guard.Rule(
                            available.Any(a => a.SerializedItemId == serialId),
                            "trf.prepare.not_available",
                            "The serial is not available in the sending store (it may be issued, reserved, or already on another transfer).");
                        line.SerializedItemId = serialId;
                        line.LotId = null;
                        inputs.Add(new DocumentLineInput(line.ItemTypeId, 1, serialId, null));
                    }
                    else if (type.IsLotTracked)
                    {
                        Guard.Rule(choice.LotId is not null, "trf.prepare.lot", "Choose the lot for this item.");
                        var lots = await data.ListAvailableLotsAsync(request.FromStoreId, line.ItemTypeId, ct).ConfigureAwait(false);
                        Guard.Rule(lots.Any(l => l.LotId == choice.LotId && l.Quantity >= line.Quantity), "trf.prepare.lot_quantity", "The lot does not hold that quantity in the sending store.");
                        line.LotId = choice.LotId;
                        line.SerializedItemId = null;
                        inputs.Add(new DocumentLineInput(line.ItemTypeId, line.Quantity, null, choice.LotId));
                    }
                    else
                    {
                        inputs.Add(new DocumentLineInput(line.ItemTypeId, line.Quantity, null, null));
                    }
                }

                var draft = await documents.CreateDraftAsync(
                    new CreateDocument(
                        DocumentKinds.Transfer, request.UnitId, clock.UtcNow, inputs, request.FromStoreId, request.ToStoreId, PresenceCode: HoldingPresences.InTransit,
                        SourceReference: request.TransferNumber, AuthorityReference: request.AuthorityReference, Remarks: $"Transfer {request.TransferNumber}, carrier {request.CarrierName}"),
                    user,
                    ct).ConfigureAwait(false);
                request.DispatchDocumentId = draft.Id;
                request.StatusCode = TransferRequestStatuses.Prepared;
                request.PreparedByUserId = user;
                request.PreparedAt = clock.UtcNow;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new TransferStepResult(request.Id, request.StatusCode, draft.DocumentNumber);
            },
            cancellationToken);
    }

    /// <summary>Ammunition has its own account (REQ-05-06): a transfer carries ammunition or other stores, never both. Same rule as <c>DocumentService</c>, which W6 does not pass through.</summary>
    private async Task RequireSeparateAmmunitionAccountAsync(IEnumerable<Guid> itemTypeIds, CancellationToken ct)
    {
        if (!await administration.GetBooleanAsync(SettingKeys.SeparateAmmunitionAccount, true, ct).ConfigureAwait(false))
        {
            return;
        }

        var ammunition = 0;
        var other = 0;
        foreach (var id in itemTypeIds)
        {
            if ((await inventory.FindItemTypeAsync(id, ct).ConfigureAwait(false))?.IsAmmunition == true)
            {
                ammunition++;
            }
            else
            {
                other++;
            }
        }

        Guard.Rule(ammunition == 0 || other == 0, "trf.request.mixed_account", "Ammunition is kept in its own account. Raise a separate transfer for the ammunition and one for the arms and other stores.");
    }

    private async Task<bool> HasAmmunitionAsync(IEnumerable<Guid> itemTypeIds, CancellationToken ct)
    {
        foreach (var id in itemTypeIds.Distinct())
        {
            if ((await inventory.FindItemTypeAsync(id, ct).ConfigureAwait(false))?.IsAmmunition == true)
            {
                return true;
            }
        }

        return false;
    }

    public Task<TransferStepResult> VerifyAsync(Guid requestId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var request = Require(await data.FindRequestAsync(requestId, ct).ConfigureAwait(false));
                await gate.DemandVerifyAsync(request.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                TransferRules.RequireMove(request.StatusCode, TransferRequestStatuses.Verified);
                TransferRules.RequireVerifierIsNotPreparer(user, request.PreparedByUserId);
                request.StatusCode = TransferRequestStatuses.Verified;
                request.VerifiedByUserId = user;
                request.VerifiedAt = clock.UtcNow;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new TransferStepResult(request.Id, request.StatusCode);
            },
            cancellationToken);

    // ---- step 4: the carrier takes custody ---------------------------------------------------------------------------------

    /// <summary>The Kote NCO records that the named carrier took custody and signed. The dispatch is posted by the system; the items leave the store IN TRANSIT.</summary>
    public Task<TransferStepResult> CarrierSignAsync(CarrierSignTransfer command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var request = Require(await data.FindRequestAsync(command.RequestId, ct).ConfigureAwait(false));
                await gate.DemandPrepareAsync(request.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                TransferRules.RequireMove(request.StatusCode, TransferRequestStatuses.InTransit);
                var dispatchId = request.DispatchDocumentId ?? Guid.Empty;
                var dispatch = Guard.Found(await transactions.FindDocumentAsync(dispatchId, ct).ConfigureAwait(false), "Dispatch voucher", dispatchId);
                Guard.Rule(dispatch.StatusCode == DocumentStatuses.Draft, "trf.carrier.not_draft", "The dispatch voucher is no longer a draft.");
                var system = await systemActor.GetUserIdAsync(ct).ConfigureAwait(false);
                await engine.ValidateAsync(dispatch, ct).ConfigureAwait(false);
                dispatch.SubmittedAt = clock.UtcNow;
                await engine.PostAsync(dispatch, system, ct).ConfigureAwait(false);
                request.StatusCode = TransferRequestStatuses.InTransit;
                request.CarrierSignedAt = clock.UtcNow;
                request.CarrierRecordedByUserId = user;
                request.CarrierSignReference = Guard.Optional(command.Reference);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new TransferStepResult(request.Id, request.StatusCode, dispatch.DocumentNumber);
            },
            cancellationToken);
    }

    // ---- step 5: the consignee receives, or the items come back, or are lost -----------------------------------------------

    public Task<TransferStepResult> ReceiveAsync(ReceiveTransfer command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var request = Require(await data.FindRequestAsync(command.RequestId, ct).ConfigureAwait(false));
                var to = Guard.Found(await organization.FindStoreAsync(request.ToStoreId, ct).ConfigureAwait(false), "Store", request.ToStoreId);
                await gate.DemandReceiveAsync(to.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                TransferRules.RequireMove(request.StatusCode, TransferRequestStatuses.Transferred);
                var consignee = Guard.Required(command.ConsigneeName, "Consignee");
                var now = clock.UtcNow;
                var receipt = await documents.BuildDispatchReceiptDraftAsync(
                    new CreateDispatchReceipt(request.DispatchDocumentId!.Value, now, SourceReference: request.TransferNumber, Remarks: $"Received by {consignee}"),
                    user,
                    ct).ConfigureAwait(false);
                receipt.AcknowledgedByUserId = user;
                receipt.AcknowledgedAt = now;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                var system = await systemActor.GetUserIdAsync(ct).ConfigureAwait(false);
                await engine.ValidateAsync(receipt, ct).ConfigureAwait(false);
                receipt.SubmittedAt = now;
                await engine.PostAsync(receipt, system, ct).ConfigureAwait(false);
                request.StatusCode = TransferRequestStatuses.Transferred;
                request.ReceivedByUserId = user;
                request.ReceivedAt = now;
                request.ConsigneeName = consignee;
                request.ReceiptDocumentId = receipt.Id;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new TransferStepResult(request.Id, request.StatusCode, receipt.DocumentNumber);
            },
            cancellationToken);
    }

    /// <summary>The carrier brings the items back, or the consignee refuses them: the dispatch is reversed by the system and the items are back in the sending store.</summary>
    public Task<TransferStepResult> ReturnToKoteAsync(TransferReasonCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var request = Require(await data.FindRequestAsync(command.RequestId, ct).ConfigureAwait(false));
                await gate.DemandPrepareAsync(request.UnitId, ct).ConfigureAwait(false);
                await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var reason = Guard.Required(command.Reason, "Reason");
                TransferRules.RequireMove(request.StatusCode, TransferRequestStatuses.ReturnedToKote);
                var created = await documents.CreateReversalAsync(
                    new CreateReversal(request.DispatchDocumentId!.Value, clock.UtcNow, $"Transfer {request.TransferNumber} returned to the Kote: {reason}"), ct).ConfigureAwait(false);
                var reversal = Guard.Found(await transactions.FindDocumentAsync(created.DocumentId, ct).ConfigureAwait(false), "Reversal", created.DocumentId);
                var system = await systemActor.GetUserIdAsync(ct).ConfigureAwait(false);
                await engine.ValidateAsync(reversal, ct).ConfigureAwait(false);
                reversal.SubmittedAt = clock.UtcNow;
                await engine.PostAsync(reversal, system, ct).ConfigureAwait(false);
                request.StatusCode = TransferRequestStatuses.ReturnedToKote;
                request.StatusReason = reason;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new TransferStepResult(request.Id, request.StatusCode, reversal.DocumentNumber);
            },
            cancellationToken);
    }

    /// <summary>The items never arrived: the Kote JCO reports them lost in transit and a W7 missing-item discrepancy is opened at once for every line.</summary>
    public Task<TransferStepResult> ReportLostAsync(TransferReasonCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var request = Require(await data.FindRequestAsync(command.RequestId, ct).ConfigureAwait(false));
                await gate.DemandVerifyAsync(request.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var reason = Guard.Required(command.Reason, "Reason");
                TransferRules.RequireMove(request.StatusCode, TransferRequestStatuses.LostInTransit);
                var now = clock.UtcNow;
                var local = await administration.ToLocalDateAsync(now, ct).ConfigureAwait(false);
                var listed = new List<string>();
                foreach (var line in await data.GetLinesAsync(request.Id, ct).ConfigureAwait(false))
                {
                    var discrepancy = new Discrepancy
                    {
                        DiscrepancyNumber = await numbers.NextAsync(RecordSeries.Discrepancy, local.Year, ct).ConfigureAwait(false),
                        DiscrepancyTypeCode = DiscrepancyTypes.MissingItem,
                        UnitId = request.UnitId,
                        StoreId = request.FromStoreId,
                        ItemTypeId = line.ItemTypeId,
                        SerializedItemId = line.SerializedItemId,
                        LotId = line.LotId,
                        QuantityDifference = -line.Quantity,
                        SourceCode = DiscrepancySources.Other,
                        DetectedAt = now,
                        RecordedByUserId = user,
                    };
                    data.Add(discrepancy);
                    data.Add(new DiscrepancyNote { DiscrepancyId = discrepancy.Id, NotedAt = now, NoteText = $"Transfer {request.TransferNumber} lost in transit: {reason}", RecordedByUserId = user });
                    listed.Add(discrepancy.DiscrepancyNumber);
                }

                request.StatusCode = TransferRequestStatuses.LostInTransit;
                request.StatusReason = reason;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new TransferStepResult(request.Id, request.StatusCode, null, listed);
            },
            cancellationToken);
    }

    /// <summary>
    /// The hourly sweep (W6, "no acknowledgement within the set days"). Only when TRANSFER_ACK_DAYS is set AND TRANSFER_ACK_AUTO_DISCREPANCY is "true" does it
    /// open one missing-item discrepancy per line of each late transfer, once. The request stays IN_TRANSIT, so a late acknowledgement can still be recorded.
    /// Returns the number of transfers it raised discrepancies for.
    /// </summary>
    public Task<int> SweepAcknowledgementsAsync(CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var enabled = string.Equals((await administration.GetSettingValueAsync(SettingKeys.TransferAckAutoDiscrepancy, ct).ConfigureAwait(false))?.Trim(), "true", StringComparison.OrdinalIgnoreCase);
                var days = await AckDaysAsync(ct).ConfigureAwait(false);
                if (!enabled || days is not { } limit)
                {
                    return 0;
                }

                var now = clock.UtcNow;
                var today = await administration.ToLocalDateAsync(now, ct).ConfigureAwait(false);
                var system = await systemActor.GetUserIdAsync(ct).ConfigureAwait(false);
                var raised = 0;
                foreach (var request in await data.ListAwaitingAcknowledgementAsync(ct).ConfigureAwait(false))
                {
                    var signed = await administration.ToLocalDateAsync(request.CarrierSignedAt!.Value, ct).ConfigureAwait(false);
                    if (signed.AddDays(limit) >= today || await data.HasAckDiscrepancyAsync(request.TransferNumber, ct).ConfigureAwait(false))
                    {
                        continue;
                    }

                    foreach (var line in await data.GetLinesAsync(request.Id, ct).ConfigureAwait(false))
                    {
                        var discrepancy = new Discrepancy
                        {
                            DiscrepancyNumber = await numbers.NextAsync(RecordSeries.Discrepancy, today.Year, ct).ConfigureAwait(false),
                            DiscrepancyTypeCode = DiscrepancyTypes.MissingItem,
                            UnitId = request.UnitId,
                            StoreId = request.FromStoreId,
                            ItemTypeId = line.ItemTypeId,
                            SerializedItemId = line.SerializedItemId,
                            LotId = line.LotId,
                            QuantityDifference = -line.Quantity,
                            SourceCode = DiscrepancySources.Other,
                            DetectedAt = now,
                            RecordedByUserId = system,
                        };
                        data.Add(discrepancy);
                        data.Add(new DiscrepancyNote
                        {
                            DiscrepancyId = discrepancy.Id, NotedAt = now, RecordedByUserId = system,
                            NoteText = $"Transfer {request.TransferNumber}: no acknowledgement within {limit} days of the carrier taking custody (automatic).",
                        });
                    }

                    raised++;
                }

                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return raised;
            },
            cancellationToken);

    /// <summary>Withdraws a request before the carrier has taken the items. A drafted dispatch voucher is cancelled with it.</summary>
    public Task<TransferStepResult> CancelAsync(TransferReasonCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var request = Require(await data.FindRequestAsync(command.RequestId, ct).ConfigureAwait(false));
                await gate.DemandRaiseAsync(request.UnitId, ct).ConfigureAwait(false);
                await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var reason = Guard.Required(command.Reason, "Reason");
                TransferRules.RequireMove(request.StatusCode, TransferRequestStatuses.Cancelled);
                if (request.DispatchDocumentId is { } draft)
                {
                    await documents.CancelAsync(draft, $"Transfer {request.TransferNumber} cancelled: {reason}", ct).ConfigureAwait(false);
                }

                request.StatusCode = TransferRequestStatuses.Cancelled;
                request.StatusReason = reason;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new TransferStepResult(request.Id, request.StatusCode);
            },
            cancellationToken);
    }

    // ---- step 6: the primary account entry -----------------------------------------------------------------------------------

    /// <summary>Only when the acknowledgement is in (TRANSFERRED) or the items are back (RETURNED TO KOTE) does the Quartermaster make the account entry, which closes the request.</summary>
    public Task<TransferStepResult> AccountAsync(Guid requestId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var request = Require(await data.FindRequestAsync(requestId, ct).ConfigureAwait(false));
                await gate.DemandAccountAsync(request.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(
                    request.StatusCode is TransferRequestStatuses.Transferred or TransferRequestStatuses.ReturnedToKote,
                    "trf.account.stage",
                    "The account entry is made once the consignee's signed acknowledgement is in, or the items are back in the Kote.");
                TransferRules.RequireMove(request.StatusCode, TransferRequestStatuses.Closed);
                var now = clock.UtcNow;
                request.StatusCode = TransferRequestStatuses.Closed;
                request.AccountedByUserId = user;
                request.AccountedAt = now;
                request.ClosedAt = now;
                if (request.ReturnsRequestId is { } original && request.ReceivedAt is not null
                    && await data.FindRequestAsync(original, ct).ConfigureAwait(false) is { BroughtBackAt: null } earlier)
                {
                    earlier.BroughtBackAt = now;
                }

                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new TransferStepResult(request.Id, request.StatusCode);
            },
            cancellationToken);

    // ---- reading ---------------------------------------------------------------------------------------------------------------

    public async Task<TransferRequestView> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var request = Require(await data.FindRequestAsync(id, cancellationToken).ConfigureAwait(false));
        await RequireViewAsync(request, cancellationToken).ConfigureAwait(false);
        return await ViewOfAsync(request, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<TransferRequestSummary>> ListAsync(TransferFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        Guard.Rule(filter.UnitId != Guid.Empty, "trf.request.unit_required", "The unit is required.");
        Guard.Rule(filter.StatusCode is null || TransferRequestStatuses.All.Contains(filter.StatusCode), "trf.request.status_invalid", "The status is not a transfer request status.");
        await gate.DemandViewAsync(filter.UnitId, cancellationToken).ConfigureAwait(false);
        var today = await administration.ToLocalDateAsync(clock.UtcNow, cancellationToken).ConfigureAwait(false);
        var ackDays = await AckDaysAsync(cancellationToken).ConfigureAwait(false);
        var result = new List<TransferRequestSummary>();
        foreach (var r in await data.ListAsync(filter, cancellationToken).ConfigureAwait(false))
        {
            if (filter.PendingOnly && r.StatusCode is TransferRequestStatuses.Closed or TransferRequestStatuses.Cancelled or TransferRequestStatuses.Rejected)
            {
                continue;
            }

            var lines = await data.GetLinesAsync(r.Id, cancellationToken).ConfigureAwait(false);
            result.Add(new TransferRequestSummary(
                r.Id, r.TransferNumber, r.StatusCode, (await organization.FindStoreAsync(r.FromStoreId, cancellationToken).ConfigureAwait(false))?.Name,
                (await organization.FindStoreAsync(r.ToStoreId, cancellationToken).ConfigureAwait(false))?.Name, r.AuthorityReference, r.CarrierName, r.IsTemporary, r.ExpectedReturnOn,
                r.RequestedAt, lines.Count, IsOverdue(r, today), IsAckOverdue(r, ackDays)));
        }

        return result;
    }

    /// <summary>Serials (or lots) that can be put on a line of a request: in the sending store and free of any other claim.</summary>
    public async Task<IReadOnlyList<TransferAvailableItem>> AvailableAsync(Guid requestId, Guid lineId, CancellationToken cancellationToken)
    {
        var request = Require(await data.FindRequestAsync(requestId, cancellationToken).ConfigureAwait(false));
        await gate.DemandPrepareAsync(request.UnitId, cancellationToken).ConfigureAwait(false);
        var line = (await data.GetLinesAsync(requestId, cancellationToken).ConfigureAwait(false)).FirstOrDefault(l => l.Id == lineId);
        Guard.Rule(line is not null, "trf.line.unknown", "The line does not belong to this request.");
        var type = Guard.Found(await inventory.FindItemTypeAsync(line!.ItemTypeId, cancellationToken).ConfigureAwait(false), "Item type", line.ItemTypeId);
        return type.IsSerialized
            ? await data.ListAvailableSerialsAsync(request.FromStoreId, line.ItemTypeId, request.Id, cancellationToken).ConfigureAwait(false)
            : type.IsLotTracked ? await data.ListAvailableLotsAsync(request.FromStoreId, line.ItemTypeId, cancellationToken).ConfigureAwait(false) : [];
    }

    // ---- helpers -----------------------------------------------------------------------------------------------------------------

    private static TransferRequest Require(TransferRequest? request)
    {
        Guard.Rule(request is not null, "trf.request.not_found", "The transfer request does not exist.");
        return request!;
    }

    private async Task RequireViewAsync(TransferRequest request, CancellationToken ct)
    {
        try
        {
            await gate.DemandViewAsync(request.UnitId, ct).ConfigureAwait(false);
        }
        catch (AccessDeniedException)
        {
            var to = Guard.Found(await organization.FindStoreAsync(request.ToStoreId, ct).ConfigureAwait(false), "Store", request.ToStoreId);
            await gate.DemandViewAsync(to.UnitId, ct).ConfigureAwait(false);
        }
    }

    private async Task<int?> AckDaysAsync(CancellationToken ct)
    {
        var raw = await administration.GetSettingValueAsync(SettingKeys.TransferAckDays, ct).ConfigureAwait(false);
        return int.TryParse(raw, out var days) && days > 0 ? days : null;
    }

    private static bool IsOverdue(TransferRequest r, DateOnly today) =>
        r.IsTemporary && r.ExpectedReturnOn is { } due && due < today && r.BroughtBackAt is null
        && r.StatusCode is TransferRequestStatuses.Transferred or TransferRequestStatuses.Closed;

    private bool IsAckOverdue(TransferRequest r, int? days) =>
        days is { } d && r.StatusCode == TransferRequestStatuses.InTransit && r.CarrierSignedAt is { } signed && signed.AddDays(d) < clock.UtcNow;

    private async Task<TransferRequestView> ViewOfAsync(TransferRequest r, CancellationToken ct)
    {
        var from = await organization.FindStoreAsync(r.FromStoreId, ct).ConfigureAwait(false);
        var to = Guard.Found(await organization.FindStoreAsync(r.ToStoreId, ct).ConfigureAwait(false), "Store", r.ToStoreId);
        var lines = new List<TransferLineView>();
        foreach (var line in await data.GetLinesAsync(r.Id, ct).ConfigureAwait(false))
        {
            var name = (await inventory.FindItemTypeAsync(line.ItemTypeId, ct).ConfigureAwait(false))?.Nomenclature;
            var serial = line.SerializedItemId is { } s ? (await inventory.FindSerializedItemAsync(s, ct).ConfigureAwait(false))?.SerialNumber : null;
            var lot = line.LotId is { } l ? (await inventory.FindLotAsync(l, ct).ConfigureAwait(false))?.LotNumber : null;
            lines.Add(new TransferLineView(line.Id, line.LineNo, line.ItemTypeId, name, line.Quantity, line.SerializedItemId, serial, line.LotId, lot));
        }

        var dispatch = r.DispatchDocumentId is { } d ? (await transactions.FindDocumentAsync(d, ct).ConfigureAwait(false))?.DocumentNumber : null;
        var receipt = r.ReceiptDocumentId is { } rd ? (await transactions.FindDocumentAsync(rd, ct).ConfigureAwait(false))?.DocumentNumber : null;
        var today = await administration.ToLocalDateAsync(clock.UtcNow, ct).ConfigureAwait(false);
        return new TransferRequestView(
            r.Id, r.TransferNumber, r.UnitId, r.FromStoreId, from?.Name, r.ToStoreId, to.Name, to.UnitId, r.AuthorityReference, r.CarrierName, r.IsTemporary,
            r.ExpectedReturnOn, r.StatusCode, r.RequestedByUserId, r.RequestedAt, r.ApprovedAt, r.PreparedAt, r.DispatchDocumentId, dispatch, r.VerifiedAt, r.CarrierSignedAt,
            r.CarrierSignReference, r.ReceivedAt, r.ConsigneeName, r.ReceiptDocumentId, receipt, r.AccountedAt, r.ClosedAt, r.Remarks, r.StatusReason, IsOverdue(r, today),
            IsAckOverdue(r, await AckDaysAsync(ct).ConfigureAwait(false)),
            r.ApprovedByUserId, r.PreparedByUserId, r.VerifiedByUserId, r.CarrierRecordedByUserId, r.ReceivedByUserId, r.AccountedByUserId, lines);
    }
}
