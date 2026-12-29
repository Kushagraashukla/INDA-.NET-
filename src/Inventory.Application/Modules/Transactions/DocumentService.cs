using System.Globalization;
using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Approvals;
using Inventory.Application.Modules.Inventory;
using Inventory.Application.Modules.Organization;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Transactions;

namespace Inventory.Application.Modules.Transactions;

/// <summary>
/// Transaction document workflow (DATABASE_DESIGN T33–T35): create a numbered draft, replace its
/// lines, submit (post at once when no approval applies, otherwise request approval), revise a
/// rejected document, cancel a draft, and create reversals. Posted documents are never changed:
/// corrections are reversals and corrected documents that reference the original (§7.2).
/// Issues are created through the Assignments module (PD-12).
/// </summary>
public sealed class DocumentService(
    ITransactionData data,
    IInventoryData inventory,
    IOrganizationData organization,
    IAdministrationReader administration,
    IAccessControl access,
    ApprovalService approvals,
    PostingEngine engine,
    IUnitOfWork unitOfWork,
    IClock clock,
    IEnumerable<IDocumentEventHandler> handlers,
    IPermanentIssueControls permanentIssue,
    IDispatchReceiptGuard dispatchGuard)
{
    public Task<DocumentCreated> CreateAsync(CreateDocument command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        Guard.Rule(command.DocumentKindCode != DocumentKinds.Issue, "trx.issue.via_assignment", "Issues are created as assignments (with their issue document).");
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var maker = await DemandMakerAsync(command.UnitId, command.FromStoreId, ct).ConfigureAwait(false);
                var document = await CreateDraftAsync(command, maker, ct).ConfigureAwait(false);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new DocumentCreated(document.Id, document.DocumentNumber);
            },
            cancellationToken);
    }

    /// <summary>Reversal draft of a posted document; its lines mirror the original lines (§4.6.1).</summary>
    public Task<DocumentCreated> CreateReversalAsync(CreateReversal command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var original = Guard.Found(await data.FindDocumentAsync(command.OriginalDocumentId, ct).ConfigureAwait(false), "Document", command.OriginalDocumentId);
                var maker = await DemandMakerAsync(original.UnitId, null, ct).ConfigureAwait(false);
                Guard.Rule(original.StatusCode == DocumentStatuses.Posted, "trx.reversal.not_posted", "Only a posted document can be reversed.");
                Guard.Rule(
                    original.DocumentKindCode is not (DocumentKinds.Reversal or DocumentKinds.IdentifierCorrection),
                    "trx.reversal.kind",
                    "Reversals and identifier corrections are corrected by a new document, not reversed.");
                Guard.Rule(!await data.IsUnderReviewAsync(original.Id, ct).ConfigureAwait(false), "trx.under_review",
                    "This record is preserved while a discrepancy raised from it is open. It can only be corrected through the discrepancy.");
                Guard.Rule(!await data.IsReversedAsync(original.Id, ct).ConfigureAwait(false), "trx.reversal.exists", "The document has already been reversed.");
                Guard.Rule(command.EffectiveAt >= original.EffectiveAt, "trx.reversal.before_original", "A reversal cannot take effect before the original document.");
                var reason = Guard.Required(command.Reason, "Reason");
                await CheckEffectiveAtAsync(command.EffectiveAt, ct).ConfigureAwait(false);

                var document = await NewDocumentAsync(DocumentKinds.Reversal, original.UnitId, command.EffectiveAt, maker, ct).ConfigureAwait(false);
                document.ReversesDocumentId = original.Id;
                document.FromStoreId = original.FromStoreId;
                document.ToStoreId = original.ToStoreId;
                document.OwnerUnitId = original.OwnerUnitId;
                document.Remarks = reason;
                foreach (var line in await data.GetLinesAsync(original.Id, ct).ConfigureAwait(false))
                {
                    data.Add(new DocumentLine
                    {
                        DocumentId = document.Id,
                        LineNo = line.LineNo,
                        ItemTypeId = line.ItemTypeId,
                        SerializedItemId = line.SerializedItemId,
                        LotId = line.LotId,
                        Quantity = line.Quantity,
                        PersonId = line.PersonId,
                        TeamId = line.TeamId,
                        RelatedLineId = line.Id,
                    });
                }

                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new DocumentCreated(document.Id, document.DocumentNumber);
            },
            cancellationToken);
    }

    /// <summary>
    /// Receipt draft that takes in a posted dispatch (a TRANSFER sent <c>IN_TRANSIT</c>) at its
    /// destination store. Its lines mirror the dispatch exactly and cannot be changed; a dispatch that
    /// does not match what arrived stays in transit (no partial or adjusted receipt is invented here).
    /// The maker needs document rights on the receiving store's unit.
    /// </summary>
    public Task<DocumentCreated> CreateDispatchReceiptAsync(CreateDispatchReceipt command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var dispatch = Guard.Found(await data.FindDocumentAsync(command.DispatchDocumentId, ct).ConfigureAwait(false), "Document", command.DispatchDocumentId);
                Guard.Rule(dispatch.ToStoreId is not null, "trx.dispatch.not_posted", "Only a posted dispatch can be received.");
                Guard.Rule(
                    !await dispatchGuard.IsTransferDispatchAsync(dispatch.Id, ct).ConfigureAwait(false),
                    "trx.dispatch.transfer_request",
                    "This dispatch belongs to a transfer request. Record the consignee's acknowledgement on the transfer desk.");
                var store = Guard.Found(await organization.FindStoreAsync(dispatch.ToStoreId!.Value, ct).ConfigureAwait(false), "Store", dispatch.ToStoreId.Value);
                var maker = await DemandMakerAsync(store.UnitId, null, ct).ConfigureAwait(false);
                var document = await BuildDispatchReceiptDraftAsync(command, maker, ct).ConfigureAwait(false);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new DocumentCreated(document.Id, document.DocumentNumber);
            },
            cancellationToken);
    }

    /// <summary>
    /// The draft receipt of a posted dispatch, made for <paramref name="maker"/> inside the caller's transaction (not saved here, no permission check:
    /// the caller has already decided who may act). Used by the W6 transfer workflow; <see cref="CreateDispatchReceiptAsync"/> adds the permission check.
    /// </summary>
    public async Task<TransactionDocument> BuildDispatchReceiptDraftAsync(CreateDispatchReceipt command, Guid maker, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var dispatch = Guard.Found(await data.FindDocumentAsync(command.DispatchDocumentId, cancellationToken).ConfigureAwait(false), "Document", command.DispatchDocumentId);
        Guard.Rule(dispatch.IsDispatch && dispatch.StatusCode == DocumentStatuses.Posted, "trx.dispatch.not_posted", "Only a posted dispatch can be received.");
        Guard.Rule(!await data.IsReversedAsync(dispatch.Id, cancellationToken).ConfigureAwait(false), "trx.dispatch.reversed", "The dispatch has been reversed.");
        Guard.Rule(!await data.HasLiveDispatchReceiptAsync(dispatch.Id, cancellationToken).ConfigureAwait(false), "trx.dispatch.received", "This dispatch already has a receipt.");
        var store = Guard.Found(await organization.FindStoreAsync(dispatch.ToStoreId!.Value, cancellationToken).ConfigureAwait(false), "Store", dispatch.ToStoreId.Value);
        Guard.Rule(command.EffectiveAt >= dispatch.EffectiveAt, "trx.dispatch.before_dispatch", "A receipt cannot take effect before the dispatch.");
        await CheckEffectiveAtAsync(command.EffectiveAt, cancellationToken).ConfigureAwait(false);
        Guard.Rule(command.ToCustodianAppointmentId is null || command.ToCustodianPersonId is null, "trx.header.custodian", "Name one custodian: an appointment or a person.");

        var document = await NewDocumentAsync(DocumentKinds.Receipt, store.UnitId, command.EffectiveAt, maker, cancellationToken).ConfigureAwait(false);
        document.DispatchDocumentId = dispatch.Id;
        document.ToStoreId = dispatch.ToStoreId;
        document.ToCustodianAppointmentId = command.ToCustodianAppointmentId;
        document.ToCustodianPersonId = command.ToCustodianPersonId;
        document.AuthorityReference = dispatch.AuthorityReference;
        document.SourceReference = Guard.Optional(command.SourceReference) ?? dispatch.DocumentNumber;
        document.Remarks = Guard.Optional(command.Remarks);
        foreach (var line in await data.GetLinesAsync(dispatch.Id, cancellationToken).ConfigureAwait(false))
        {
            data.Add(new DocumentLine
            {
                DocumentId = document.Id,
                LineNo = line.LineNo,
                ItemTypeId = line.ItemTypeId,
                SerializedItemId = line.SerializedItemId,
                LotId = line.LotId,
                Quantity = line.Quantity,
                RelatedLineId = line.Id,
            });
        }

        return document;
    }

    /// <summary>
    /// The receiving party acknowledges a draft receipt, issue or return before it is sent (Kote SOP #52, #58, #64).
    /// A receipt against a dispatch is acknowledged by the receiving user. A plain receipt is acknowledged by the named
    /// receiving authority (a person record). An issue is acknowledged by the person it
    /// is issued to; a return by the person returning the items (the recording user is the second party). Recorded with who and when.
    /// </summary>
    public async Task AcknowledgeAsync(Guid documentId, Guid? personId, CancellationToken cancellationToken)
    {
        var document = Guard.Found(await data.FindDocumentAsync(documentId, cancellationToken).ConfigureAwait(false), "Document", documentId);
        Guard.Rule(DocumentKinds.RequiresAcknowledgement(document.DocumentKindCode), "trx.acknowledge.not_applicable", "This kind of record is not acknowledged.");
        var user = await DemandMakerAsync(document.UnitId, null, cancellationToken).ConfigureAwait(false);
        Guard.Rule(document.IsEditable, "trx.document.not_draft", "Only a draft record can be acknowledged.");
        Guard.Rule(document.AcknowledgedAt is null && await data.FindAcknowledgementAsync(document.Id, cancellationToken).ConfigureAwait(false) is null, "trx.acknowledge.done", "The record has already been acknowledged.");
        switch (document.DocumentKindCode)
        {
            case DocumentKinds.Receipt when document.DispatchDocumentId is null:
                Guard.Rule(personId is not null, "trx.acknowledge.person", "Name the receiving authority who acknowledges the items.");
                break;
            case DocumentKinds.Issue or DocumentKinds.Return:
                // The soldier who holds (or held) the items acknowledges; when not named, the person of the issue is used.
                var expected = await HolderOfIssueAsync(document, cancellationToken).ConfigureAwait(false);
                personId ??= expected;
                Guard.Rule(personId is not null, "trx.acknowledge.person", "Name the person who acknowledges the items.");
                Guard.Rule(expected is null || expected == personId, "trx.acknowledge.wrong_person", "Only the person the items are issued to can acknowledge them.");
                break;
            default:
                break;
        }

        if (document.DispatchDocumentId is not null)
        {
            document.AcknowledgedByUserId = user;
            document.AcknowledgedAt = clock.UtcNow;
        }
        else
        {
            data.Add(new DocumentAcknowledgement { DocumentId = document.Id, AcknowledgedByUserId = user, PersonId = personId, AcknowledgedAt = clock.UtcNow });
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
    /// <summary>The person an issue is made to (or a return comes from): the responsible person of a team issue, else the line's person.</summary>
    private async Task<Guid?> HolderOfIssueAsync(TransactionDocument document, CancellationToken cancellationToken)
    {
        var issue = document;
        var lines = await data.GetLinesAsync(document.Id, cancellationToken).ConfigureAwait(false);
        if (document.DocumentKindCode == DocumentKinds.Return)
        {
            var related = lines.Select(l => l.RelatedLineId).FirstOrDefault(r => r is not null);
            var issueLine = related is null ? null : await data.FindLineAsync(related.Value, cancellationToken).ConfigureAwait(false);
            issue = issueLine is null ? null : await data.FindDocumentAsync(issueLine.DocumentId, cancellationToken).ConfigureAwait(false);
            if (issue is null)
            {
                return null;
            }

            lines = await data.GetLinesAsync(issue.Id, cancellationToken).ConfigureAwait(false);
        }

        return issue.ResponsiblePersonId ?? lines.Select(l => l.PersonId).FirstOrDefault(p => p is not null);
    }

    /// <summary>Replaces all lines of a draft (lines are editable only while DRAFT, also enforced by trigger).</summary>
    public Task ReplaceLinesAsync(Guid documentId, IReadOnlyList<DocumentLineInput> lines, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var document = Guard.Found(await data.FindDocumentAsync(documentId, ct).ConfigureAwait(false), "Document", documentId);
                await DemandMakerAsync(document.UnitId, document.FromStoreId, ct).ConfigureAwait(false);
                Guard.Rule(document.IsEditable, "trx.document.not_draft", "Only a draft document can be changed.");
                Guard.Rule(document.DocumentKindCode is not (DocumentKinds.Reversal or DocumentKinds.Issue) && document.DispatchDocumentId is null, "trx.document.lines_fixed",
                    "The lines of reversals, issues and receipts against a dispatch are fixed when they are created.");
                foreach (var line in await data.GetLinesAsync(documentId, ct).ConfigureAwait(false))
                {
                    data.Remove(line);
                }

                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                await AddLinesAsync(document, lines, ct).ConfigureAwait(false);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    /// <summary>Replaces the lines of a draft without checking permissions: the caller (the receipt voucher) authorizes and runs it in a write transaction.</summary>
    public async Task ReplaceDraftLinesCoreAsync(Guid documentId, IReadOnlyList<DocumentLineInput> lines, CancellationToken cancellationToken)
    {
        var document = Guard.Found(await data.FindDocumentAsync(documentId, cancellationToken).ConfigureAwait(false), "Document", documentId);
        Guard.Rule(document.IsEditable, "trx.document.not_draft", "Only a draft document can be changed.");
        foreach (var line in await data.GetLinesAsync(documentId, cancellationToken).ConfigureAwait(false))
        {
            data.Remove(line);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await AddLinesAsync(document, lines, cancellationToken).ConfigureAwait(false);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Cancels a draft without checking permissions (the caller authorizes; used when a receipt is cancelled). Already cancelled drafts are left alone.</summary>
    public async Task CancelDraftCoreAsync(Guid documentId, string reason, CancellationToken cancellationToken)
    {
        var document = Guard.Found(await data.FindDocumentAsync(documentId, cancellationToken).ConfigureAwait(false), "Document", documentId);
        if (document.StatusCode == DocumentStatuses.Cancelled)
        {
            return;
        }

        Guard.Rule(document.IsEditable, "trx.document.not_draft", "Only a draft document can be cancelled.");
        document.StatusCode = DocumentStatuses.Cancelled;
        document.Remarks = document.Remarks is null ? $"Cancelled: {reason}" : $"{document.Remarks} | Cancelled: {reason}";
        foreach (var handler in handlers)
        {
            await handler.OnCancelledAsync(document, cancellationToken).ConfigureAwait(false);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Shrinks a draft to what was accepted, without checking permissions (the caller authorizes): lines not in <paramref name="keep"/> are removed;
    /// listed lines get the given (smaller or equal) quantity.
    /// </summary>
    public async Task TrimDraftLinesCoreAsync(Guid documentId, IReadOnlyDictionary<Guid, int> keep, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(keep);
        var document = Guard.Found(await data.FindDocumentAsync(documentId, cancellationToken).ConfigureAwait(false), "Document", documentId);
        Guard.Rule(document.IsEditable, "trx.document.not_draft", "Only a draft document can be changed.");
        foreach (var line in await data.GetLinesAsync(documentId, cancellationToken).ConfigureAwait(false))
        {
            if (!keep.TryGetValue(line.Id, out var quantity))
            {
                data.Remove(line);
            }
            else
            {
                Guard.Rule(quantity > 0 && quantity <= line.Quantity, "trx.document.trim", "A line can only be reduced.");
                line.Quantity = quantity;
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Posts a draft without the generic maker/approval route (the caller authorizes and runs it in a write transaction): used when the
    /// Quartermaster accepts a receipt on the receiving board's signed certificate. Validation, the ammunition-account rule and the posting itself are the ordinary ones.
    /// </summary>
    public async Task PostDraftCoreAsync(Guid documentId, Guid postedByUserId, CancellationToken cancellationToken)
    {
        var document = Guard.Found(await data.FindDocumentAsync(documentId, cancellationToken).ConfigureAwait(false), "Document", documentId);
        Guard.Rule(document.StatusCode == DocumentStatuses.Draft, "trx.document.not_draft", "Only a draft document can be posted.");
        await CheckAmmunitionAccountAsync(document, cancellationToken).ConfigureAwait(false);
        await engine.ValidateAsync(document, cancellationToken).ConfigureAwait(false);
        document.SubmittedAt = clock.UtcNow;
        await engine.PostAsync(document, postedByUserId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Submits a draft: it is validated against current stock; when no approval applies it is posted
    /// at once by the maker (who then needs the post permission), otherwise an approval request is created.
    /// </summary>
    public Task<SubmissionResult> SubmitAsync(Guid documentId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var document = Guard.Found(await data.FindDocumentAsync(documentId, ct).ConfigureAwait(false), "Document", documentId);
                var user = await DemandMakerAsync(document.UnitId, document.FromStoreId, ct).ConfigureAwait(false);
                Guard.Rule(document.StatusCode == DocumentStatuses.Draft, "trx.document.not_draft", "Only a draft document can be submitted.");
                Guard.Rule(
                    !await permanentIssue.IsHandoverVoucherAsync(document.Id, ct).ConfigureAwait(false),
                    "trx.w1.controlled",
                    "This voucher belongs to a permanent issue: it is completed through the handover steps (verification, acknowledgement and witness), not submitted for approval.");
                var kind = document.DocumentKindCode;
                Guard.Rule(
                    document.DispatchDocumentId is null || document.AcknowledgedAt is not null,
                    "trx.acknowledge.required",
                    "The receiving user must acknowledge the dispatched items before the receipt is sent.");
                Guard.Rule(
                    !DocumentKinds.RequiresReferences(kind) || !await administration.GetBooleanAsync(SettingKeys.RequireReferences, true, ct).ConfigureAwait(false)
                        || (!string.IsNullOrWhiteSpace(document.AuthorityReference) && !string.IsNullOrWhiteSpace(document.SourceReference)),
                    "trx.references.required",
                    "Give the authority (order or sanction) and the voucher or document reference before sending this record.");
                Guard.Rule(
                    !DocumentKinds.RequiresAcknowledgement(kind) || document.AcknowledgedAt is not null
                        || await data.FindAcknowledgementAsync(document.Id, ct).ConfigureAwait(false) is not null
                        || !await administration.GetBooleanAsync(SettingKeys.RequireAcknowledgement, true, ct).ConfigureAwait(false),
                    "trx.acknowledge.required",
                    "The receiving party must acknowledge this record before it is sent.");
                await CheckAmmunitionAccountAsync(document, ct).ConfigureAwait(false);
                if (kind == DocumentKinds.WriteOff && await administration.GetBooleanAsync(SettingKeys.RequireWriteOffBasis, true, ct).ConfigureAwait(false))
                {
                    foreach (var line in await data.GetLinesAsync(document.Id, ct).ConfigureAwait(false))
                    {
                        Guard.Rule(
                            await data.HasWriteOffBasisAsync(line.ItemTypeId, line.SerializedItemId, document.UnitId, ct).ConfigureAwait(false),
                            "trx.writeoff.basis",
                            "A write-off needs an approved condemnation or a closed loss report for the item first.");
                    }
                }

                await engine.ValidateAsync(document, ct).ConfigureAwait(false);

                var controlled = await CheckControlledAsync(document, ct).ConfigureAwait(false);
                var request = await approvals.SubmitAsync(
                    new ApprovalSubmission(DocumentKinds.ActionCode(document.DocumentKindCode), ApprovalSubjects.Document, document.Id,
                        document.DocumentNumber, document.UnitId, document.MakerUserId, controlled),
                    ct).ConfigureAwait(false);
                document.SubmittedAt = clock.UtcNow;
                if (request is null)
                {
                    await access.DemandAsync(PermissionCatalog.DocumentPost, document.UnitId, ct).ConfigureAwait(false);
                    await engine.PostAsync(document, user, ct).ConfigureAwait(false);
                    return new SubmissionResult(document.StatusCode, null);
                }

                document.StatusCode = DocumentStatuses.Submitted;
                document.ApprovalRequestId = request.Id;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new SubmissionResult(document.StatusCode, request.Id);
            },
            cancellationToken);

    /// <summary>
    /// REQ-05-06 / REQ-03-03: ammunition has its own account. A document carries ammunition or arms, never both, and a document of
    /// ammunition is sent only by the ammunition custodian (permission <c>amm.account</c>). Setting <c>SEPARATE_AMMUNITION_ACCOUNT</c>.
    /// </summary>
    private async Task CheckAmmunitionAccountAsync(TransactionDocument document, CancellationToken cancellationToken)
    {
        if (!await administration.GetBooleanAsync(SettingKeys.SeparateAmmunitionAccount, true, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        var ammunition = 0;
        var other = 0;
        var lines = await data.GetLinesAsync(document.Id, cancellationToken).ConfigureAwait(false);
        foreach (var line in lines)
        {
            if ((await inventory.FindItemTypeAsync(line.ItemTypeId, cancellationToken).ConfigureAwait(false))?.IsAmmunition == true)
            {
                ammunition++;
            }
            else
            {
                other++;
            }
        }

        Guard.Rule(ammunition == 0 || other == 0, "trx.account.mixed", "Ammunition is kept in its own account. Put the ammunition on a separate document from the arms and other stores.");
        if (ammunition > 0)
        {
            await access.DemandAsync(PermissionCatalog.AmmunitionAccount, document.UnitId, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Safeguards for controlled items (setting <c>CONTROLLED_ITEM_SAFEGUARDS</c>, on unless switched off; the exact
    /// rules are pending unit confirmation): the movement needs an authorisation reference and is never posted
    /// without a second person's approval. Returns whether the document carries controlled items.
    /// </summary>
    private async Task<bool> CheckControlledAsync(TransactionDocument document, CancellationToken cancellationToken)
    {
        if (!await administration.GetBooleanAsync(SettingKeys.ControlledItemSafeguards, true, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        var controlled = false;
        foreach (var line in await data.GetLinesAsync(document.Id, cancellationToken).ConfigureAwait(false))
        {
            controlled |= (await inventory.FindItemTypeAsync(line.ItemTypeId, cancellationToken).ConfigureAwait(false))!.IsControlled;
        }

        // Returns and reversals refer to the authorised record they undo; the rest must name their authority.
        Guard.Rule(
            !controlled || document.AuthorityReference is not null
                || document.DocumentKindCode is DocumentKinds.Return or DocumentKinds.DutyIn or DocumentKinds.MaintenanceIn or DocumentKinds.Reversal,
            "trx.controlled.authority",
            "This record moves controlled items: give the authorisation reference (order or voucher).");
        return controlled;
    }

    /// <summary>REJECTED → DRAFT so the maker can revise and resubmit with a new request.</summary>
    public async Task ReviseAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var document = Guard.Found(await data.FindDocumentAsync(documentId, cancellationToken).ConfigureAwait(false), "Document", documentId);
        await DemandMakerAsync(document.UnitId, document.FromStoreId, cancellationToken).ConfigureAwait(false);
        Guard.Rule(document.StatusCode == DocumentStatuses.Rejected, "trx.document.not_rejected", "Only a rejected document can be revised.");
        document.StatusCode = DocumentStatuses.Draft;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>DRAFT → CANCELLED. The document and its number stay on record.</summary>
    public Task CancelAsync(Guid documentId, string reason, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var document = Guard.Found(await data.FindDocumentAsync(documentId, ct).ConfigureAwait(false), "Document", documentId);
                await DemandMakerAsync(document.UnitId, null, ct).ConfigureAwait(false);
                Guard.Rule(document.IsEditable, "trx.document.not_draft", "Only a draft document can be cancelled.");
                Guard.Rule(
                    !await permanentIssue.IsHandoverVoucherAsync(document.Id, ct).ConfigureAwait(false),
                    "trx.w1.controlled",
                    "This voucher belongs to a permanent issue: cancel the handover instead.");
                var text = Guard.Required(reason, "Reason");
                document.StatusCode = DocumentStatuses.Cancelled;
                document.Remarks = document.Remarks is null ? $"Cancelled: {text}" : $"{document.Remarks} | Cancelled: {text}";
                foreach (var handler in handlers)
                {
                    await handler.OnCancelledAsync(document, ct).ConfigureAwait(false);
                }

                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    /// <summary>
    /// Validates and adds a numbered draft with its lines (not saved). Used by <see cref="CreateAsync"/>
    /// and by the Assignments module for issues; the caller runs it in a write transaction.
    /// </summary>
    public async Task<TransactionDocument> CreateDraftAsync(CreateDocument command, Guid makerUserId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var kind = command.DocumentKindCode;
        Guard.Rule(DocumentKinds.All.Contains(kind) && kind != DocumentKinds.Reversal, "trx.kind.invalid", $"'{kind}' is not a document kind that can be created here.");
        await CheckEffectiveAtAsync(command.EffectiveAt, cancellationToken).ConfigureAwait(false);
        CheckHeader(command);
        if (command.CorrectsDocumentId is { } correctedId)
        {
            var corrected = Guard.Found(await data.FindDocumentAsync(correctedId, cancellationToken).ConfigureAwait(false), "Document", correctedId);
            Guard.Rule(
                corrected.StatusCode == DocumentStatuses.Posted && corrected.DocumentKindCode == kind,
                "trx.correction.original",
                "A corrected document must reference a posted document of the same kind.");
        }

        var document = await NewDocumentAsync(kind, command.UnitId, command.EffectiveAt, makerUserId, cancellationToken).ConfigureAwait(false);
        document.FromStoreId = command.FromStoreId;
        document.ToStoreId = command.ToStoreId;
        document.OwnerUnitId = command.OwnerUnitId;
        document.PresenceCode = command.PresenceCode;
        document.ToCustodianAppointmentId = command.ToCustodianAppointmentId;
        document.ToCustodianPersonId = command.ToCustodianPersonId;
        document.CorrectsDocumentId = command.CorrectsDocumentId;
        document.SourceReference = Guard.Optional(command.SourceReference);
        document.ResponsiblePersonId = command.ResponsiblePersonId;
        document.AuthorityReference = Guard.Optional(command.AuthorityReference);
        document.Remarks = Guard.Optional(command.Remarks);
        document.Purpose = Guard.Optional(command.Purpose);

        if (kind == DocumentKinds.IdentifierCorrection)
        {
            await AddCorrectionsAsync(document, command.IdentifierCorrections ?? [], cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await AddLinesAsync(document, command.Lines, cancellationToken).ConfigureAwait(false);
        }

        return document;
    }

    private async Task<Guid> DemandMakerAsync(Guid unitId, Guid? fromStoreId, CancellationToken cancellationToken)
    {
        await access.DemandAsync(PermissionCatalog.DocumentCreate, unitId, cancellationToken).ConfigureAwait(false);
        if (fromStoreId is { } storeId && await organization.FindStoreAsync(storeId, cancellationToken).ConfigureAwait(false) is { } store && store.UnitId != unitId)
        {
            // Taking stock out of a store needs authority over the store's unit as well.
            await access.DemandAsync(PermissionCatalog.DocumentCreate, store.UnitId, cancellationToken).ConfigureAwait(false);
        }

        return await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>PD-11: no future entries; back-dating at most <c>BACKDATE_MAX_DAYS</c> before entry time.</summary>
    private async Task CheckEffectiveAtAsync(DateTime effectiveAt, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        Guard.Rule(effectiveAt.ToUniversalTime() <= now, "trx.effective.future", "The effective time cannot be in the future.");
        var maxDays = await administration.GetIntegerAsync(SettingKeys.BackdateMaxDays, SettingKeys.BackdateMaxDaysSeed, cancellationToken).ConfigureAwait(false);
        Guard.Rule(
            effectiveAt.ToUniversalTime() >= now.AddDays(-maxDays),
            "trx.effective.backdate",
            $"The effective time can be at most {maxDays} days in the past.");
    }

    /// <summary>Kind-specific header requirements (§4.6.1; not expressible as SQLite checks, RR-03).</summary>
    private static void CheckHeader(CreateDocument c)
    {
        var kind = c.DocumentKindCode;
        var needsTo = kind is DocumentKinds.OpeningBalance or DocumentKinds.Receipt or DocumentKinds.AdjustmentIncrease or DocumentKinds.Transfer;
        var needsFrom = kind is DocumentKinds.Transfer or DocumentKinds.OwnershipTransfer or DocumentKinds.CustodyChange or DocumentKinds.Issue
            or DocumentKinds.DutyOut or DocumentKinds.MaintenanceOut or DocumentKinds.AdjustmentDecrease or DocumentKinds.WriteOff;
        var needsOwner = kind is DocumentKinds.OpeningBalance or DocumentKinds.Receipt or DocumentKinds.AdjustmentIncrease
            or DocumentKinds.OwnershipTransfer or DocumentKinds.AdjustmentDecrease or DocumentKinds.WriteOff;

        Guard.Rule(!needsTo || c.ToStoreId is not null, "trx.header.to_store", "The receiving store is required.");
        Guard.Rule(!needsFrom || c.FromStoreId is not null, "trx.header.from_store", "The issuing store is required.");
        Guard.Rule(needsTo || c.ToStoreId is null, "trx.header.to_store", "This kind of document has no receiving store.");
        Guard.Rule(!needsOwner || c.OwnerUnitId is not null, "trx.header.owner", "The owning unit is required.");
        Guard.Rule(c.FromStoreId is null || c.FromStoreId != c.ToStoreId, "trx.header.same_store", "The issuing and receiving stores must differ.");
        Guard.Rule(c.ToCustodianAppointmentId is null || c.ToCustodianPersonId is null, "trx.header.custodian", "Name one custodian: an appointment or a person.");
        Guard.Rule(
            kind != DocumentKinds.CustodyChange || c.ToCustodianAppointmentId is not null || c.ToCustodianPersonId is not null,
            "trx.header.custodian",
            "A custody change needs the new custodian.");
        Guard.Rule(c.PresenceCode is null || HoldingPresences.All.Contains(c.PresenceCode), "trx.header.presence", "Unknown presence.");
        Guard.Rule(
            c.PresenceCode != HoldingPresences.InTransit || kind == DocumentKinds.Transfer,
            "trx.header.presence",
            "Only a transfer can send stock in transit (a dispatch).");
        Guard.Rule(
            kind == DocumentKinds.IdentifierCorrection ? c.Lines.Count == 0 && c.IdentifierCorrections is { Count: > 0 } : c.Lines.Count > 0,
            "trx.document.lines",
            kind == DocumentKinds.IdentifierCorrection ? "An identifier correction lists corrections and no stock lines." : "A document needs at least one line.");
    }

    private async Task AddLinesAsync(TransactionDocument document, IReadOnlyList<DocumentLineInput> inputs, CancellationToken cancellationToken)
    {
        Guard.Rule(inputs.Count > 0, "trx.document.lines", "A document needs at least one line.");
        var kind = document.DocumentKindCode;
        var relatedKind = DocumentKinds.RelatedKind(kind);
        var serials = new HashSet<Guid>();
        var lineNo = 0;
        foreach (var input in inputs)
        {
            lineNo++;
            Guard.Rule(input.Quantity > 0, "trx.line.quantity", $"Line {lineNo}: quantity must be positive.");
            var itemType = Guard.Found(await inventory.FindItemTypeAsync(input.ItemTypeId, cancellationToken).ConfigureAwait(false), "Item type", input.ItemTypeId);
            if (itemType.IsSerialized)
            {
                Guard.Rule(input.SerializedItemId is not null && input.Quantity == 1, "trx.line.serial", $"Line {lineNo}: {itemType.ItemCode} is serialized; give the serial and quantity 1.");
                var item = Guard.Found(await inventory.FindSerializedItemAsync(input.SerializedItemId!.Value, cancellationToken).ConfigureAwait(false), "Serialized item", input.SerializedItemId.Value);
                Guard.Rule(item.ItemTypeId == itemType.Id, "trx.line.serial", $"Line {lineNo}: serial {item.SerialNumber} is not a {itemType.ItemCode}.");
                Guard.Rule(serials.Add(item.Id), "trx.line.serial_twice", $"Line {lineNo}: serial {item.SerialNumber} appears twice.");
            }
            else
            {
                Guard.Rule(input.SerializedItemId is null, "trx.line.serial", $"Line {lineNo}: {itemType.ItemCode} is not serialized.");
            }

            if (itemType.IsLotTracked)
            {
                Guard.Rule(input.LotId is not null, "trx.line.lot", $"Line {lineNo}: {itemType.ItemCode} is lot-tracked; give the lot.");
                var lot = Guard.Found(await inventory.FindLotAsync(input.LotId!.Value, cancellationToken).ConfigureAwait(false), "Lot", input.LotId.Value);
                Guard.Rule(lot.ItemTypeId == itemType.Id, "trx.line.lot", $"Line {lineNo}: the lot is not a lot of {itemType.ItemCode}.");
            }
            else
            {
                Guard.Rule(input.LotId is null, "trx.line.lot", $"Line {lineNo}: {itemType.ItemCode} is not lot-tracked.");
            }

            Guard.Rule(input.PersonId is null || input.TeamId is null, "trx.line.assignee", $"Line {lineNo}: name a person or a team, not both.");
            Guard.Rule(kind != DocumentKinds.Issue || input.PersonId is not null || input.TeamId is not null, "trx.line.assignee", $"Line {lineNo}: an issue line needs the person or team.");
            Guard.Rule(kind != DocumentKinds.DutyOut || input.PersonId is not null, "trx.line.drawn_by", $"Line {lineNo}: a duty-out line needs the person drawing the items.");

            var line = new DocumentLine
            {
                DocumentId = document.Id,
                LineNo = lineNo,
                ItemTypeId = itemType.Id,
                SerializedItemId = input.SerializedItemId,
                LotId = input.LotId,
                Quantity = input.Quantity,
                PersonId = input.PersonId,
                TeamId = input.TeamId,
                ReturnConditionValueId = input.ReturnConditionValueId,
                LineRemarks = Guard.Optional(input.LineRemarks),
            };

            if (relatedKind is null)
            {
                Guard.Rule(
                    input.RelatedLineId is null && input.QuantityReturned is null && input.QuantityExpended is null && input.CasesDeposited is null,
                    "trx.line.return_fields",
                    $"Line {lineNo}: return details only apply to returns.");
            }
            else
            {
                await FillReturnLineAsync(line, input, itemType, relatedKind, cancellationToken).ConfigureAwait(false);
            }

            data.Add(line);
        }
    }

    /// <summary>Return-type line: references a posted line of the matching kind and the same item (partial returns allowed).</summary>
    private async Task FillReturnLineAsync(DocumentLine line, DocumentLineInput input, ItemType itemType, string relatedKind, CancellationToken cancellationToken)
    {
        Guard.Rule(input.RelatedLineId is not null, "trx.line.related", $"Line {line.LineNo}: reference the {relatedKind} line being returned.");
        var related = Guard.Found(await data.FindLineAsync(input.RelatedLineId!.Value, cancellationToken).ConfigureAwait(false), "Document line", input.RelatedLineId.Value);
        var relatedDocument = await data.FindDocumentAsync(related.DocumentId, cancellationToken).ConfigureAwait(false);
        Guard.Rule(
            relatedDocument is { StatusCode: DocumentStatuses.Posted } && relatedDocument.DocumentKindCode == relatedKind,
            "trx.line.related",
            $"Line {line.LineNo}: the referenced line must be on a posted {relatedKind} document.");
        Guard.Rule(
            related.ItemTypeId == line.ItemTypeId && related.SerializedItemId == line.SerializedItemId && related.LotId == line.LotId,
            "trx.line.related_item",
            $"Line {line.LineNo}: the item differs from the referenced line.");

        line.RelatedLineId = related.Id;
        line.PersonId ??= related.PersonId;
        line.TeamId ??= line.PersonId is null ? related.TeamId : null;

        if (relatedKind == DocumentKinds.DutyOut)
        {
            var expended = input.QuantityExpended ?? 0;
            Guard.Rule(expended == 0 || itemType.IsConsumable, "trx.line.expended", $"Line {line.LineNo}: only consumable items can be expended.");
            Guard.Rule(input.CasesDeposited is null || itemType.RequiresCaseReturn, "trx.line.cases", $"Line {line.LineNo}: cases are only deposited for items that require case return.");
            var returned = input.QuantityReturned ?? line.Quantity - expended;
            Guard.Rule(returned >= 0 && returned + expended == line.Quantity, "trx.line.accounted", $"Line {line.LineNo}: returned plus expended must equal the quantity.");
            line.QuantityReturned = returned;
            line.QuantityExpended = input.QuantityExpended;
            line.CasesDeposited = input.CasesDeposited;
        }
        else
        {
            Guard.Rule(
                input.QuantityReturned is null && input.QuantityExpended is null && input.CasesDeposited is null,
                "trx.line.return_fields",
                $"Line {line.LineNo}: returned/expended/cases only apply to duty returns.");
        }
    }

    private async Task AddCorrectionsAsync(TransactionDocument document, IReadOnlyList<IdentifierCorrectionInput> inputs, CancellationToken cancellationToken)
    {
        foreach (var input in inputs)
        {
            var item = Guard.Found(await inventory.FindSerializedItemAsync(input.SerializedItemId, cancellationToken).ConfigureAwait(false), "Serialized item", input.SerializedItemId);
            var newValue = Guard.Required(input.NewValue, "New value");
            string oldValue;
            if (input.IdentifierTypeValueId is { } typeId)
            {
                var identifier = await inventory.FindIdentifierAsync(item.Id, typeId, cancellationToken).ConfigureAwait(false);
                Guard.Rule(identifier is not null, "trx.correction.identifier", $"Serial {item.SerialNumber} has no identifier of that type.");
                oldValue = identifier!.IdentifierValue;
            }
            else
            {
                oldValue = item.SerialNumber;
            }

            Guard.Rule(oldValue != newValue, "trx.correction.same", "The new value equals the current value.");
            data.Add(new IdentifierCorrection
            {
                DocumentId = document.Id,
                SerializedItemId = item.Id,
                IdentifierTypeValueId = input.IdentifierTypeValueId,
                OldValue = oldValue,
                NewValue = newValue,
            });
        }
    }

    /// <summary>New draft header with the next number of the unit's series for the kind and year (T32).</summary>
    private async Task<TransactionDocument> NewDocumentAsync(string kind, Guid unitId, DateTime effectiveAt, Guid makerUserId, CancellationToken cancellationToken)
    {
        var unit = Guard.Found(await organization.FindUnitAsync(unitId, cancellationToken).ConfigureAwait(false), "Unit", unitId);
        var year = (await administration.ToLocalDateAsync(effectiveAt.ToUniversalTime(), cancellationToken).ConfigureAwait(false)).Year;
        var series = await data.FindSeriesAsync(unitId, kind, year, cancellationToken).ConfigureAwait(false);
        if (series is null)
        {
            series = new DocumentSeries { UnitId = unitId, DocumentKindCode = kind, CalendarYear = year, Prefix = $"{unit.UnitCode}/{kind}/" };
            data.Add(series);
        }

        series.LastNumber++;
        var document = new TransactionDocument
        {
            DocumentKindCode = kind,
            DocumentNumber = string.Create(CultureInfo.InvariantCulture, $"{series.Prefix}{year}/{series.LastNumber:D5}"),
            UnitId = unitId,
            EffectiveAt = effectiveAt.ToUniversalTime(),
            CreatedAt = clock.UtcNow,
            MakerUserId = makerUserId,
        };
        data.Add(document);
        return document;
    }
}
