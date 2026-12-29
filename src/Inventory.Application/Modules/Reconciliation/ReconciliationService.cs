using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Approvals;
using Inventory.Application.Modules.Inventory;
using Inventory.Application.Modules.Personnel;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Reconciliation;
using Inventory.Domain.Modules.Transactions;

namespace Inventory.Application.Modules.Reconciliation;

/// <summary>Persistence port of the Reconciliation module (tracked entities).</summary>
public interface IReconciliationData
{
    Task<Verification?> FindVerificationAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<CountLine>> GetCountLinesAsync(Guid verificationId, CancellationToken cancellationToken);

    Task<bool> MemberExistsAsync(Guid verificationId, Guid personId, CancellationToken cancellationToken);

    Task<Discrepancy?> FindDiscrepancyAsync(Guid id, CancellationToken cancellationToken);

    Task<LossReport?> FindLossReportAsync(Guid id, CancellationToken cancellationToken);

    Task<ReviewAction?> FindReviewActionAsync(Guid id, CancellationToken cancellationToken);

    Task<Board?> FindBoardAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> GetAppointmentRoleIdsAsync(Guid appointmentId, CancellationToken cancellationToken);

    Task<AppointmentRole?> FindAppointmentRoleAsync(Guid appointmentId, Guid roleId, CancellationToken cancellationToken);

    void Remove(object entity);

    Task<Handover?> FindHandoverAsync(Guid id, CancellationToken cancellationToken);

    Task<PrivateArm?> FindPrivateArmAsync(Guid id, CancellationToken cancellationToken);

    Task<ControlledDocument?> FindControlledDocumentAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Versions of a document code, newest first.</summary>
    Task<IReadOnlyList<ControlledDocument>> GetControlledVersionsAsync(string documentCode, CancellationToken cancellationToken);

    /// <summary>Kind of the latest movement of the arm, or null when it was never deposited.</summary>
    Task<string?> LastPrivateArmMovementAsync(Guid privateArmId, CancellationToken cancellationToken);

    void Add(object entity);
}

/// <summary>Resolution proposed for a discrepancy; ADJUSTED and WRITTEN_OFF must reference a posted ledger document.</summary>
public sealed record ProposeResolution(Guid DiscrepancyId, string ResolutionCode, string Remarks, Guid? ResolutionDocumentId = null);

/// <summary>
/// Stock verification and discrepancies (DATABASE_DESIGN §4.10, CR-14): counts are compared with a
/// ledger snapshot (book quantity + watermark); differences become discrepancies that are investigated
/// (append-only notes) and resolved with maker-checker approval (<c>REC.RESOLUTION</c>). Balances are
/// never overwritten: a stock correction is a posted adjustment or write-off document. A discrepancy
/// flags an issue; it never determines guilt.
/// </summary>
public sealed class ReconciliationService(
    IReconciliationData data,
    ITransactionData transactions,
    IInventoryData inventory,
    IPersonnelData personnel,
    IAccessControl access,
    ApprovalService approvals,
    IRecordNumbers numbers,
    IAdministrationReader administration,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    public Task<Guid> StartVerificationAsync(
        Guid unitId, Guid? storeId, DateTime startedAt, string? sourceReference, string? remarks, CancellationToken cancellationToken) =>
        StartVerificationAsync(unitId, storeId, startedAt, sourceReference, remarks, isAnnual: false, isBlindCount: false, cancellationToken);

    /// <summary>Starts a verification with optional annual verification and blind-count modes (book figures stay hidden until completion).</summary>
    public Task<Guid> StartVerificationAsync(
        Guid unitId, Guid? storeId, DateTime startedAt, string? sourceReference, string? remarks, bool isAnnual, bool isBlindCount, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await access.DemandAsync(PermissionCatalog.ReconciliationRecord, unitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(startedAt.ToUniversalTime() <= clock.UtcNow, "rec.verification.future", "The start time cannot be in the future.");
                var year = (await administration.ToLocalDateAsync(clock.UtcNow, ct).ConfigureAwait(false)).Year;
                var verification = new Verification
                {
                    VerificationNumber = await numbers.NextAsync(RecordSeries.Verification, year, ct).ConfigureAwait(false),
                    UnitId = unitId,
                    StoreId = storeId,
                    StartedAt = startedAt.ToUniversalTime(),
                    RecordedByUserId = user,
                    SourceReference = Guard.Optional(sourceReference),
                    Remarks = VerificationModes.Apply(Guard.Optional(remarks), isAnnual, isBlindCount),
                };
                data.Add(verification);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return verification.Id;
            },
            cancellationToken);

    public async Task AddMemberAsync(Guid verificationId, Guid personId, string? memberRole, CancellationToken cancellationToken)
    {
        var verification = await OpenVerificationAsync(verificationId, cancellationToken).ConfigureAwait(false);
        Guard.Found(await personnel.FindPersonAsync(personId, cancellationToken).ConfigureAwait(false), "Person", personId);
        Guard.Rule(!await data.MemberExistsAsync(verification.Id, personId, cancellationToken).ConfigureAwait(false), "rec.member.exists", "The person is already a board member.");
        data.Add(new VerificationMember { VerificationId = verification.Id, PersonId = personId, MemberRole = Guard.Optional(memberRole) });
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Records a physical count. The book quantity is snapshotted from the ledger (for the verification's
    /// store, if any) together with its watermark, so the comparison can be reproduced later.
    /// </summary>
    public Task<Guid> RecordCountAsync(
        Guid verificationId, Guid itemTypeId, Guid? serializedItemId, Guid? lotId, int countedQuantity, string? remarks, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var verification = await OpenVerificationAsync(verificationId, ct).ConfigureAwait(false);
                var itemType = Guard.Found(await inventory.FindItemTypeAsync(itemTypeId, ct).ConfigureAwait(false), "Item type", itemTypeId);
                Guard.Rule(itemType.IsSerialized == serializedItemId is not null, "rec.count.serial", "Give the serial for serialized items, and only for them.");
                Guard.Rule(countedQuantity >= 0 && (serializedItemId is null || countedQuantity <= 1), "rec.count.quantity", "The counted quantity is invalid.");
                Guard.Rule(
                    !(await data.GetCountLinesAsync(verificationId, ct).ConfigureAwait(false))
                        .Any(l => l.ItemTypeId == itemTypeId && l.SerializedItemId == serializedItemId && l.LotId == lotId),
                    "rec.count.exists",
                    "This item has already been counted in the verification.");

                var (book, watermark) = await transactions.GetBookQuantityAsync(itemTypeId, serializedItemId, lotId, verification.StoreId, ct).ConfigureAwait(false);
                var line = new CountLine
                {
                    VerificationId = verificationId,
                    ItemTypeId = itemTypeId,
                    SerializedItemId = serializedItemId,
                    LotId = lotId,
                    BookQuantity = book,
                    BookEntrySeq = watermark,
                    CountedQuantity = countedQuantity,
                    Remarks = Guard.Optional(remarks),
                };
                data.Add(line);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return line.Id;
            },
            cancellationToken);

    /// <summary>Completes the verification and raises one discrepancy per count line whose count differs from the book.</summary>
    public Task<IReadOnlyList<Guid>> CompleteVerificationAsync(Guid verificationId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync<IReadOnlyList<Guid>>(
            async ct =>
            {
                var verification = await OpenVerificationAsync(verificationId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var now = clock.UtcNow;
                var year = (await administration.ToLocalDateAsync(now, ct).ConfigureAwait(false)).Year;
                var raised = new List<Guid>();
                var lines = await data.GetCountLinesAsync(verificationId, ct).ConfigureAwait(false);
                if (VerificationModes.IsAnnual(verification.Remarks))
                {
                    Guard.Rule(lines.Count > 0, "rec.verification.empty", "Record at least one count before completing an annual verification.");
                }
                foreach (var line in lines.Where(l => l.Difference != 0))
                {
                    var discrepancy = new Discrepancy
                    {
                        DiscrepancyNumber = await numbers.NextAsync(RecordSeries.Discrepancy, year, ct).ConfigureAwait(false),
                        DiscrepancyTypeCode = line.Difference > 0
                            ? DiscrepancyTypes.QuantityExcess
                            : line.SerializedItemId is null ? DiscrepancyTypes.QuantityShort : DiscrepancyTypes.MissingItem,
                        UnitId = verification.UnitId,
                        StoreId = verification.StoreId,
                        ItemTypeId = line.ItemTypeId,
                        SerializedItemId = line.SerializedItemId,
                        LotId = line.LotId,
                        QuantityDifference = line.Difference,
                        SourceCode = DiscrepancySources.Verification,
                        SourceCountLineId = line.Id,
                        DetectedAt = now,
                        RecordedByUserId = user,
                    };
                    data.Add(discrepancy);
                    raised.Add(discrepancy.Id);
                }

                verification.StatusCode = VerificationStatuses.Completed;
                verification.CompletedAt = now;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return raised;
            },
            cancellationToken);

    /// <summary>Append-only investigation note; an OPEN discrepancy moves to UNDER_INVESTIGATION.</summary>
    public async Task AddNoteAsync(Guid discrepancyId, string noteText, CancellationToken cancellationToken)
    {
        var discrepancy = await WorkableDiscrepancyAsync(discrepancyId, cancellationToken).ConfigureAwait(false);
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        data.Add(new DiscrepancyNote { DiscrepancyId = discrepancy.Id, NotedAt = clock.UtcNow, NoteText = Guard.Required(noteText, "Note"), RecordedByUserId = user });
        if (discrepancy.StatusCode == DiscrepancyStatuses.Open)
        {
            discrepancy.StatusCode = DiscrepancyStatuses.UnderInvestigation;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Records the person accountable for the item and, optionally, the personnel flag raised for it (no guilt is implied).</summary>
    public async Task SetResponsiblePersonAsync(Guid discrepancyId, Guid personId, Guid? personnelFlagId, CancellationToken cancellationToken)
    {
        var discrepancy = await WorkableDiscrepancyAsync(discrepancyId, cancellationToken).ConfigureAwait(false);
        Guard.Found(await personnel.FindPersonAsync(personId, cancellationToken).ConfigureAwait(false), "Person", personId);
        if (personnelFlagId is { } flagId)
        {
            var flag = Guard.Found(await personnel.FindFlagAsync(flagId, cancellationToken).ConfigureAwait(false), "Personnel flag", flagId);
            Guard.Rule(flag.PersonId == personId, "rec.flag.person", "The flag belongs to another person.");
        }

        discrepancy.ResponsiblePersonId = personId;
        discrepancy.PersonnelFlagId = personnelFlagId;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Proposes the resolution and submits it for approval; resolved at once only when no approval applies.</summary>
    public Task<string> ProposeResolutionAsync(ProposeResolution command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var discrepancy = await WorkableDiscrepancyAsync(command.DiscrepancyId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(DiscrepancyResolutions.All.Contains(command.ResolutionCode), "rec.resolution.code", "Unknown resolution.");
                Guard.Rule(discrepancy.StatusCode != DiscrepancyStatuses.PendingApproval, "rec.resolution.pending", "A resolution is already awaiting approval.");
                if (DiscrepancyResolutions.NeedsDocument(command.ResolutionCode) || command.ResolutionDocumentId is not null)
                {
                    await CheckResolutionDocumentAsync(command, ct).ConfigureAwait(false);
                }

                discrepancy.ResolutionCode = command.ResolutionCode;
                discrepancy.ResolutionRemarks = Guard.Required(command.Remarks, "Resolution remarks");
                discrepancy.ResolutionDocumentId = command.ResolutionDocumentId;
                var request = await approvals.SubmitAsync(
                    new ApprovalSubmission(ApprovalActions.Resolution, ApprovalSubjects.Discrepancy, discrepancy.Id, discrepancy.DiscrepancyNumber, discrepancy.UnitId, user),
                    ct).ConfigureAwait(false);
                if (request is null)
                {
                    DiscrepancyApprovalHandler.Resolve(discrepancy, clock.UtcNow);
                }
                else
                {
                    discrepancy.StatusCode = DiscrepancyStatuses.PendingApproval;
                    discrepancy.ApprovalRequestId = request.Id;
                }

                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return discrepancy.StatusCode;
            },
            cancellationToken);
    }

    private async Task CheckResolutionDocumentAsync(ProposeResolution command, CancellationToken cancellationToken)
    {
        Guard.Rule(command.ResolutionDocumentId is not null, "rec.resolution.document", "This resolution needs the posted adjustment or write-off document.");
        var document = Guard.Found(
            await transactions.FindDocumentAsync(command.ResolutionDocumentId!.Value, cancellationToken).ConfigureAwait(false), "Document", command.ResolutionDocumentId.Value);
        var allowed = command.ResolutionCode switch
        {
            DiscrepancyResolutions.Adjusted => document.DocumentKindCode is DocumentKinds.AdjustmentIncrease or DocumentKinds.AdjustmentDecrease,
            DiscrepancyResolutions.WrittenOff => document.DocumentKindCode == DocumentKinds.WriteOff,
            _ => document.DocumentKindCode is DocumentKinds.Receipt or DocumentKinds.AdjustmentIncrease or DocumentKinds.Return or DocumentKinds.DutyIn,
        };
        Guard.Rule(allowed, "rec.resolution.document_kind", "The document kind does not match the resolution.");
        Guard.Rule(document.StatusCode == DocumentStatuses.Posted, "rec.resolution.document_posted", "The resolution document must be posted first.");
    }

    private async Task<Verification> OpenVerificationAsync(Guid verificationId, CancellationToken cancellationToken)
    {
        var verification = Guard.Found(await data.FindVerificationAsync(verificationId, cancellationToken).ConfigureAwait(false), "Verification", verificationId);
        await access.DemandAsync(PermissionCatalog.ReconciliationRecord, verification.UnitId, cancellationToken).ConfigureAwait(false);
        Guard.Rule(verification.StatusCode == VerificationStatuses.Open, "rec.verification.closed", "The verification is no longer open.");
        return verification;
    }

    private async Task<Discrepancy> WorkableDiscrepancyAsync(Guid discrepancyId, CancellationToken cancellationToken)
    {
        var discrepancy = Guard.Found(await data.FindDiscrepancyAsync(discrepancyId, cancellationToken).ConfigureAwait(false), "Discrepancy", discrepancyId);
        await access.DemandAsync(PermissionCatalog.ReconciliationRecord, discrepancy.UnitId, cancellationToken).ConfigureAwait(false);
        Guard.Rule(!discrepancy.IsFinal, "rec.discrepancy.final", "The discrepancy is already resolved or cancelled.");
        return discrepancy;
    }
}

/// <summary>Approved resolution → RESOLVED; rejected → back UNDER_INVESTIGATION with the proposal cleared.</summary>
public sealed class DiscrepancyApprovalHandler(IReconciliationData data, IClock clock) : IApprovalOutcomeHandler
{
    public string SubjectType => ApprovalSubjects.Discrepancy;

    public async Task OnApprovedAsync(ApprovalRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var discrepancy = Guard.Found(await data.FindDiscrepancyAsync(request.SubjectId, cancellationToken).ConfigureAwait(false), "Discrepancy", request.SubjectId);
        Resolve(discrepancy, clock.UtcNow);
    }

    public async Task OnRejectedAsync(ApprovalRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var discrepancy = Guard.Found(await data.FindDiscrepancyAsync(request.SubjectId, cancellationToken).ConfigureAwait(false), "Discrepancy", request.SubjectId);
        discrepancy.StatusCode = DiscrepancyStatuses.UnderInvestigation;
        discrepancy.ResolutionCode = null;
        discrepancy.ResolutionRemarks = null;
        discrepancy.ResolutionDocumentId = null;
    }

    internal static void Resolve(Discrepancy discrepancy, DateTime now)
    {
        discrepancy.StatusCode = DiscrepancyStatuses.Resolved;
        discrepancy.ResolvedAt = now;
    }
}

/// <summary>
/// PD-06: a posted duty return whose deposited cases fall short of the rounds expended raises a
/// CASES_SHORT discrepancy (one case per expended round assumed). Only flags the shortfall.
/// </summary>
public sealed class DutyReturnDiscrepancyHandler(
    IReconciliationData data, ITransactionData transactions, IInventoryData inventory, IRecordNumbers numbers, IClock clock) : IDocumentEventHandler
{
    public async Task OnPostedAsync(TransactionDocument document, IReadOnlyList<DocumentLine> lines, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(lines);
        if (document.DocumentKindCode != DocumentKinds.DutyIn)
        {
            return;
        }

        foreach (var line in lines.Where(l => l.QuantityExpended is > 0))
        {
            var itemType = await inventory.FindItemTypeAsync(line.ItemTypeId, cancellationToken).ConfigureAwait(false);
            var shortfall = (line.CasesDeposited ?? 0) - line.QuantityExpended!.Value;
            if (itemType is not { RequiresCaseReturn: true } || shortfall >= 0)
            {
                continue;
            }

            var dutyOut = await transactions.FindLineAsync(line.RelatedLineId!.Value, cancellationToken).ConfigureAwait(false);
            var dutyOutDocument = await transactions.FindDocumentAsync(dutyOut!.DocumentId, cancellationToken).ConfigureAwait(false);
            data.Add(new Discrepancy
            {
                DiscrepancyNumber = await numbers.NextAsync(RecordSeries.Discrepancy, clock.UtcNow.Year, cancellationToken).ConfigureAwait(false),
                DiscrepancyTypeCode = DiscrepancyTypes.CasesShort,
                UnitId = document.UnitId,
                StoreId = document.FromStoreId ?? dutyOutDocument?.FromStoreId,
                ItemTypeId = line.ItemTypeId,
                LotId = line.LotId,
                QuantityDifference = shortfall,
                SourceCode = DiscrepancySources.DutyReturn,
                SourceDocumentLineId = line.Id,
                ResponsiblePersonId = line.PersonId,
                DetectedAt = clock.UtcNow,
                RecordedByUserId = document.MakerUserId,
            });
        }
    }

    public Task OnCancelledAsync(TransactionDocument document, CancellationToken cancellationToken) => Task.CompletedTask;
}
