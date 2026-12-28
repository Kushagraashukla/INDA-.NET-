using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Approvals;
using Inventory.Application.Modules.Identity;
using Inventory.Application.Modules.Inventory;
using Inventory.Application.Modules.Maintenance;
using Inventory.Application.Modules.Organization;
using Inventory.Application.Modules.Personnel;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Demands;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Maintenance;
using Inventory.Domain.Modules.Reconciliation;
using Inventory.Domain.Modules.Transactions;

namespace Inventory.Application.Modules.Demands;

/// <summary>
/// W2 Daily Duty Issue and Return. The indent (company Havildar, approved by the Company Commander through the ordinary approval
/// engine) never moves stock. The Kote NCO prepares a <c>DUTY_OUT</c> draft per serial or lot, the Kote JCO counter-checks it, and
/// only then is it posted through the existing <see cref="PostingEngine"/> (a controlled item still waits for its second-person
/// approval, as the safeguard requires). The soldier acknowledges receipt; the return is prepared by the Kote NCO against the
/// original serial and verified by the Kote JCO before the <c>DUTY_IN</c> is posted. Day-close is the Kote JCO's reconciliation: no
/// issue line leaves it without a return, an interim handover, a reason or a discrepancy. Every step checks permission and the
/// maker-checker separation here on the backend.
/// </summary>
public sealed class DutyService(
    IDutyData data,
    IInventoryData inventory,
    IPersonnelData personnel,
    IOrganizationData organization,
    ITransactionData transactions,
    ApprovalService approvals,
    DocumentService documents,
    PostingEngine engine,
    MaintenanceService maintenance,
    SystemActor systemActor,
    IAccessControl access,
    IRecordNumbers numbers,
    IAdministrationReader administration,
    IUnitOfWork unitOfWork,
    IClock clock,
    IEnumerable<IDocumentEventHandler> documentHandlers)
{
    private const string ConditionServiceable = "SERVICEABLE";
    private const string ConditionDefect = "DEFECT_REPORTED";
    private const string KoteJcoRole = "KOTE_JCO";
    private const string CommanderRole = "COY_COMMANDER";
    private const string QuartermasterRole = "QUARTERMASTER";

    // ---- step 1: the Company Havildar raises the indent ------------------------------------------------------------------------

    public Task<DutyIndentSaved> CreateIndentAsync(SaveDutyIndent command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await access.DemandAsync(PermissionCatalog.DutyRaise, command.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Found(await organization.FindUnitAsync(command.UnitId, ct).ConfigureAwait(false), "Unit", command.UnitId);
                var now = clock.UtcNow;
                var local = await administration.ToLocalDateAsync(now, ct).ConfigureAwait(false);
                var indent = new DutyIndent
                {
                    IndentNumber = await numbers.NextAsync(RecordSeries.DutyIndent, local.Year, ct).ConfigureAwait(false),
                    UnitId = command.UnitId,
                    DutyReference = Guard.Required(command.DutyReference, "Duty reference"),
                    RaisedByUserId = user,
                    CreatedAt = now,
                };
                var warnings = await FillIndentAsync(indent, command, null, ct).ConfigureAwait(false);
                data.Add(indent);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new DutyIndentSaved(indent.Id, indent.IndentNumber, warnings);
            },
            cancellationToken);
    }

    /// <summary>Replaces a draft or returned indent; a submitted, approved or closed indent is never edited.</summary>
    public Task<DutyIndentSaved> UpdateIndentAsync(Guid indentId, SaveDutyIndent command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var indent = Guard.Found(await data.FindIndentAsync(indentId, ct).ConfigureAwait(false), "Duty indent", indentId);
                await access.DemandAsync(PermissionCatalog.DutyRaise, indent.UnitId, ct).ConfigureAwait(false);
                Guard.Rule(command.UnitId == indent.UnitId, "duty.indent.unit", "The unit of an indent cannot be changed.");
                Guard.Rule(indent.StatusCode is DutyIndentStatuses.Draft or DutyIndentStatuses.Returned, "duty.indent.not_editable", "Only a draft or returned indent can be corrected.");
                indent.DutyReference = Guard.Required(command.DutyReference, "Duty reference");
                data.RemoveIndentLines(await data.GetIndentLinesAsync(indent.Id, ct).ConfigureAwait(false));
                var warnings = await FillIndentAsync(indent, command, indent.Id, ct).ConfigureAwait(false);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new DutyIndentSaved(indent.Id, indent.IndentNumber, warnings);
            },
            cancellationToken);
    }

    private async Task<IReadOnlyList<string>> FillIndentAsync(DutyIndent indent, SaveDutyIndent command, Guid? exceptIndentId, CancellationToken ct)
    {
        Guard.Rule(DutyActivityTypes.All.Contains(command.ActivityTypeCode), "duty.indent.activity", "The activity type must be DUTY, PARADE or TRAINING.");
        Guard.Rule(command.Lines.Count > 0, "duty.indent.no_lines", "An indent needs at least one item for a named soldier.");
        var issueAt = command.ExpectedIssueAt.ToUniversalTime();
        var returnAt = command.ExpectedReturnAt?.ToUniversalTime();
        if (command.ActivityTypeCode != DutyActivityTypes.Training)
        {
            Guard.Rule(returnAt is not null, "duty.indent.return_required", "Give the expected return time for a duty or parade indent.");
        }

        Guard.Rule(returnAt is null || returnAt > issueAt, "duty.indent.return_before_issue", "The expected return must be after the expected issue.");
        indent.ActivityTypeCode = command.ActivityTypeCode;
        indent.ExpectedIssueAt = issueAt;
        indent.ExpectedReturnAt = returnAt;
        indent.Remarks = Guard.Optional(command.Remarks);

        var warnings = new List<string>();
        var seen = new HashSet<(Guid Person, Guid Item)>();
        var lineNo = 0;
        foreach (var input in command.Lines)
        {
            Guard.Rule(input.Quantity > 0, "duty.indent.quantity", $"Line {lineNo + 1}: the quantity must be at least 1.");
            var itemType = Guard.Found(await inventory.FindItemTypeAsync(input.ItemTypeId, ct).ConfigureAwait(false), "Item type", input.ItemTypeId);
            Guard.Rule(await AssignmentModeResolver.ResolveAsync(inventory, itemType.CategoryId, ct).ConfigureAwait(false) != AssignmentModes.Team,
                "asg.mode.team_only", $"{itemType.ItemCode} is issued to a team only, not to one soldier.");
            Guard.Rule(!itemType.IsSerialized || input.Quantity == 1, "duty.indent.serial_quantity", $"Line {lineNo + 1}: a serialized item is requested one per line, for one named soldier.");
            var person = Guard.Found(await personnel.FindPersonAsync(input.PersonId, ct).ConfigureAwait(false), "Person", input.PersonId);
            Guard.Rule(seen.Add((person.Id, itemType.Id)), "duty.indent.duplicate_line", $"Line {lineNo + 1}: the same soldier and item are already on this indent.");
            foreach (var other in await data.FindDuplicateRequestsAsync(person.Id, itemType.Id, exceptIndentId, ct).ConfigureAwait(false))
            {
                warnings.Add($"Line {lineNo + 1}: {itemType.Nomenclature} is already requested for this soldier on {other}.");
            }

            data.Add(new DutyIndentLine
            {
                IndentId = indent.Id, LineNo = ++lineNo, ItemTypeId = itemType.Id, PersonId = person.Id, RequestedQuantity = input.Quantity,
                ActivityDescription = Guard.Optional(input.ActivityDescription),
            });
        }

        return warnings;
    }

    /// <summary>Submits for approval; returns the approval request the Company Commander will decide.</summary>
    public Task<Guid> SubmitIndentAsync(Guid indentId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var indent = Guard.Found(await data.FindIndentAsync(indentId, ct).ConfigureAwait(false), "Duty indent", indentId);
                await access.DemandAsync(PermissionCatalog.DutyRaise, indent.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(indent.StatusCode is DutyIndentStatuses.Draft or DutyIndentStatuses.Returned, "duty.indent.not_submittable", "Only a draft or returned indent can be submitted.");
                Guard.Rule((await data.GetIndentLinesAsync(indent.Id, ct).ConfigureAwait(false)).Count > 0, "duty.indent.no_lines", "An indent needs at least one item for a named soldier.");
                var request = await approvals.SubmitAsync(
                    new ApprovalSubmission(ApprovalActions.DutyIndent, ApprovalSubjects.DutyIndent, indent.Id, indent.IndentNumber, indent.UnitId, user, Mandatory: true), ct).ConfigureAwait(false);
                indent.StatusCode = DutyIndentStatuses.Raised;
                indent.SubmittedAt = clock.UtcNow;
                indent.ApprovalRequestId = request!.Id;
                indent.DecisionReason = null;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return request.Id;
            },
            cancellationToken);

    /// <summary>
    /// Cancels a duty that will not happen. Allowed for a draft, returned or approved indent that has no live issue line; no stock moves.
    /// The reason is mandatory and the indent stays on record.
    /// </summary>
    public Task CancelIndentAsync(Guid indentId, string reason, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var indent = Guard.Found(await data.FindIndentAsync(indentId, ct).ConfigureAwait(false), "Duty indent", indentId);
                await access.DemandAsync(PermissionCatalog.DutyRaise, indent.UnitId, ct).ConfigureAwait(false);
                Guard.Rule(indent.StatusCode is DutyIndentStatuses.Draft or DutyIndentStatuses.Returned or DutyIndentStatuses.Approved, "duty.indent.not_cancellable",
                    "Only a draft, returned or approved indent can be cancelled; one waiting for approval is decided first.");
                var live = (await data.GetIssueLinesAsync(indent.Id, ct).ConfigureAwait(false)).Any(l => l.StatusCode is not (DutyIssueStatuses.Rejected or DutyIssueStatuses.Cancelled));
                Guard.Rule(!live, "duty.indent.issued", "Items have already been prepared or issued against this indent; return them instead of cancelling it.");
                indent.CancelReason = Guard.Required(reason, "Reason");
                indent.StatusCode = DutyIndentStatuses.Cancelled;
                foreach (var line in await data.GetIndentLinesAsync(indent.Id, ct).ConfigureAwait(false))
                {
                    line.StatusCode = DutyIndentLineStatuses.Cancelled;
                }

                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    /// <summary>A soldier who does not report (no-show): the line is cancelled with a reason; nothing has moved.</summary>
    public Task CancelIndentLineAsync(Guid indentLineId, string reason, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var line = Guard.Found(await data.FindIndentLineAsync(indentLineId, ct).ConfigureAwait(false), "Indent line", indentLineId);
                var indent = Guard.Found(await data.FindIndentAsync(line.IndentId, ct).ConfigureAwait(false), "Duty indent", line.IndentId);
                if (!await HoldsAsync(PermissionCatalog.DutyRaise, indent.UnitId, ct).ConfigureAwait(false))
                {
                    await access.DemandAsync(PermissionCatalog.DutyIssue, indent.UnitId, ct).ConfigureAwait(false);
                }

                Guard.Rule(indent.StatusCode == DutyIndentStatuses.Approved && line.StatusCode == DutyIndentLineStatuses.Open, "duty.indent.line_state", "Only an open line of an approved indent can be cancelled.");
                var live = (await data.GetIssueLinesAsync(indent.Id, ct).ConfigureAwait(false)).Any(l => l.IndentLineId == line.Id && l.StatusCode is not (DutyIssueStatuses.Rejected or DutyIssueStatuses.Cancelled));
                Guard.Rule(!live, "duty.indent.issued", "Items have already been prepared or issued against this line.");
                Guard.Required(reason, "Reason");
                line.StatusCode = DutyIndentLineStatuses.Cancelled;
                await CompleteIndentIfDoneAsync(indent, ct).ConfigureAwait(false);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    // ---- step 3: the Kote NCO prepares the issue -------------------------------------------------------------------------------

    public Task<DutyIssuePrepared> PrepareIssueAsync(PrepareDutyIssue command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var indent = Guard.Found(await data.FindIndentAsync(command.IndentId, ct).ConfigureAwait(false), "Duty indent", command.IndentId);
                var store = Guard.Found(await organization.FindStoreAsync(command.StoreId, ct).ConfigureAwait(false), "Store", command.StoreId);
                await access.DemandAsync(PermissionCatalog.DutyIssue, indent.UnitId, ct).ConfigureAwait(false);
                await access.DemandAsync(PermissionCatalog.DutyIssue, store.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(indent.StatusCode == DutyIndentStatuses.Approved, "duty.indent.not_approved", "Items are issued only against an approved indent.");
                Guard.Rule(command.Lines.Count > 0, "duty.issue.no_lines", "Choose at least one serial or quantity to issue.");

                var indentLines = (await data.GetIndentLinesAsync(indent.Id, ct).ConfigureAwait(false)).ToDictionary(l => l.Id);
                var existing = await data.GetIssueLinesAsync(indent.Id, ct).ConfigureAwait(false);
                var planned = new Dictionary<Guid, int>();
                var serials = new HashSet<Guid>();
                bool? ammunition = null;
                var drafts = new List<(DutyIndentLine Line, Domain.Modules.Inventory.ItemType Type, PrepareDutyIssueLine Input)>();
                foreach (var input in command.Lines)
                {
                    Guard.Rule(indentLines.ContainsKey(input.IndentLineId), "duty.issue.line", "The line does not belong to this indent.");
                    var line = indentLines[input.IndentLineId];
                    Guard.Rule(line.StatusCode == DutyIndentLineStatuses.Open, "duty.issue.line_closed", $"Line {line.LineNo} of the indent is no longer open.");
                    var type = Guard.Found(await inventory.FindItemTypeAsync(line.ItemTypeId, ct).ConfigureAwait(false), "Item type", line.ItemTypeId);
                    if (type.IsSerialized)
                    {
                        var serialId = input.SerializedItemId;
                        Guard.Rule(serialId is not null && input.LotId is null && input.Quantity == 1, "duty.issue.serial_required", $"Line {line.LineNo}: choose one serial for this serialized item.");
                        var item = Guard.Found(await inventory.FindSerializedItemAsync(serialId!.Value, ct).ConfigureAwait(false), "Serialized item", serialId.Value);
                        Guard.Rule(item.ItemTypeId == type.Id, "duty.issue.item_mismatch", $"Line {line.LineNo}: serial {item.SerialNumber} is not a {type.Nomenclature}.");
                        Guard.Rule(serials.Add(item.Id), "duty.issue.duplicate_serial", $"Serial {item.SerialNumber} is chosen twice.");
                        Guard.Rule(await data.FindLiveIssueLineBySerialAsync(item.Id, ct).ConfigureAwait(false) is null, "duty.issue.duplicate_serial", $"Serial {item.SerialNumber} is already prepared or out on duty.");
                    }
                    else
                    {
                        Guard.Rule(input.SerializedItemId is null && input.Quantity > 0, "duty.issue.quantity", $"Line {line.LineNo}: give the quantity to issue.");
                        if (input.LotId is { } lotId)
                        {
                            var lot = Guard.Found(await inventory.FindLotAsync(lotId, ct).ConfigureAwait(false), "Lot", lotId);
                            Guard.Rule(lot.ItemTypeId == type.Id, "duty.issue.item_mismatch", $"Line {line.LineNo}: the lot is not a {type.Nomenclature}.");
                        }
                    }

                    var already = existing.Where(e => e.IndentLineId == line.Id && e.StatusCode is not (DutyIssueStatuses.Rejected or DutyIssueStatuses.Cancelled)).Sum(e => e.Quantity)
                        + planned.GetValueOrDefault(line.Id) + input.Quantity;
                    Guard.Rule(already <= (line.ApprovedQuantity ?? line.RequestedQuantity), "duty.issue.quantity_exceeded",
                        $"Line {line.LineNo}: {already} would be issued, but only {line.ApprovedQuantity ?? line.RequestedQuantity} were approved.");
                    planned[line.Id] = planned.GetValueOrDefault(line.Id) + input.Quantity;
                    Guard.Rule(ammunition is null || ammunition == type.IsAmmunition, "trx.account.mixed", "Ammunition is kept in its own account: issue it separately from arms and other stores.");
                    ammunition = type.IsAmmunition;
                    drafts.Add((line, type, input));
                }

                if (ammunition == true)
                {
                    await access.DemandAsync(PermissionCatalog.AmmunitionAccount, store.UnitId, ct).ConfigureAwait(false);
                }

                var now = clock.UtcNow;
                var ids = new List<Guid>();
                foreach (var (line, type, input) in drafts)
                {
                    var document = await documents.CreateDraftAsync(
                        new CreateDocument(
                            DocumentKinds.DutyOut, store.UnitId, now,
                            [new DocumentLineInput(type.Id, input.Quantity, input.SerializedItemId, input.LotId, PersonId: line.PersonId)],
                            FromStoreId: store.Id, SourceReference: indent.IndentNumber, AuthorityReference: indent.IndentNumber,
                            Remarks: $"Daily duty issue against {indent.IndentNumber}"),
                        user, ct).ConfigureAwait(false);
                    await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                    var documentLine = (await transactions.GetLinesAsync(document.Id, ct).ConfigureAwait(false)).Single();
                    await engine.ValidateAsync(document, ct).ConfigureAwait(false);
                    var issueLine = new DutyIssueLine
                    {
                        IndentId = indent.Id, IndentLineId = line.Id, ItemTypeId = type.Id, PersonId = line.PersonId, SerializedItemId = input.SerializedItemId,
                        LotId = input.LotId, Quantity = input.Quantity, IssueDocumentId = document.Id, IssueDocumentLineId = documentLine.Id, PreparedByUserId = user, PreparedAt = now,
                    };
                    data.Add(issueLine);
                    ids.Add(issueLine.Id);
                    await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                }

                return new DutyIssuePrepared(ids);
            },
            cancellationToken);
    }

    // ---- Company NCO: routine daily issue, recorded directly ------------------------------------------------------------------------

    /// <summary>
    /// The Company NCO's routine issue of one serial (or lot quantity) to a soldier of the company. It needs <c>duty.direct</c> on the
    /// company only: no indent, no Commander approval, no Kote counter-check and no second-person approval of the posting. The records stay
    /// complete: a one-issue indent flagged direct, its line, the issue line (maker = the NCO) and the posted <c>DUTY_OUT</c>. The Company
    /// JCO's approval of the consolidated day sheet is the control that follows. Duplicate issue of a serial, an unserviceable serial and
    /// an item that is not in a store the company draws from are all refused exactly as in the ordinary issue.
    /// </summary>
    public Task<DirectDutyIssued> DirectIssueAsync(DirectDutyIssue command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await access.DemandAsync(PermissionCatalog.DutyDirect, command.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Found(await organization.FindUnitAsync(command.UnitId, ct).ConfigureAwait(false), "Unit", command.UnitId);
                var person = Guard.Found(await personnel.FindPersonAsync(command.PersonId, ct).ConfigureAwait(false), "Soldier", command.PersonId);
                Guard.Rule(await personnel.GetCurrentUnitIdAsync(person.Id, ct).ConfigureAwait(false) == command.UnitId, "duty.direct.soldier", "The soldier does not belong to this company.");
                var store = Guard.Found(await organization.FindStoreAsync(command.StoreId, ct).ConfigureAwait(false), "Store", command.StoreId);
                Guard.Rule(
                    store.UnitId == command.UnitId || (await organization.GetAncestorIdsAsync(command.UnitId, ct).ConfigureAwait(false)).Contains(store.UnitId),
                    "duty.direct.store", "This company does not draw from that store.");
                var type = Guard.Found(await inventory.FindItemTypeAsync(command.ItemTypeId, ct).ConfigureAwait(false), "Item type", command.ItemTypeId);
                Guard.Rule(!type.IsAmmunition, "duty.direct.ammunition", "Ammunition is not issued through the daily weapon issue.");
                if (type.IsSerialized)
                {
                    Guard.Rule(command.SerializedItemId is not null && command.LotId is null && command.Quantity == 1, "duty.issue.serial_required", "Choose one serial for this serialized item.");
                    var item = Guard.Found(await inventory.FindSerializedItemAsync(command.SerializedItemId!.Value, ct).ConfigureAwait(false), "Serialized item", command.SerializedItemId.Value);
                    Guard.Rule(item.ItemTypeId == type.Id, "duty.issue.item_mismatch", $"Serial {item.SerialNumber} is not a {type.Nomenclature}.");
                    Guard.Rule(await data.FindLiveIssueLineBySerialAsync(item.Id, ct).ConfigureAwait(false) is null, "duty.issue.duplicate_serial", $"Serial {item.SerialNumber} is already out on duty or being issued.");
                }
                else
                {
                    Guard.Rule(command.SerializedItemId is null && command.Quantity > 0, "duty.issue.quantity", "Give the quantity to issue.");
                }

                var now = clock.UtcNow;
                var local = await administration.ToLocalDateAsync(now, ct).ConfigureAwait(false);
                var indent = new DutyIndent
                {
                    IndentNumber = await numbers.NextAsync(RecordSeries.DutyIndent, local.Year, ct).ConfigureAwait(false),
                    UnitId = command.UnitId,
                    DutyReference = $"Daily issue {local:yyyy-MM-dd}",
                    ExpectedIssueAt = now,
                    StatusCode = DutyIndentStatuses.Approved,
                    RaisedByUserId = user,
                    CreatedAt = now,
                    SubmittedAt = now,
                    IsDirect = true,
                };
                var indentLine = new DutyIndentLine
                {
                    IndentId = indent.Id, LineNo = 1, ItemTypeId = type.Id, PersonId = person.Id, RequestedQuantity = command.Quantity, ApprovedQuantity = command.Quantity,
                };
                data.Add(indent);
                data.Add(indentLine);
                var document = await documents.CreateDraftAsync(
                    new CreateDocument(
                        DocumentKinds.DutyOut, store.UnitId, now,
                        [new DocumentLineInput(type.Id, command.Quantity, command.SerializedItemId, command.LotId, PersonId: person.Id)],
                        FromStoreId: store.Id, SourceReference: indent.IndentNumber, AuthorityReference: indent.IndentNumber, Remarks: $"Daily issue by the Company NCO ({indent.IndentNumber})"),
                    user, ct).ConfigureAwait(false);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                var documentLine = (await transactions.GetLinesAsync(document.Id, ct).ConfigureAwait(false)).Single();
                await engine.ValidateAsync(document, ct).ConfigureAwait(false);
                var issueLine = new DutyIssueLine
                {
                    IndentId = indent.Id, IndentLineId = indentLine.Id, ItemTypeId = type.Id, PersonId = person.Id, SerializedItemId = command.SerializedItemId, LotId = command.LotId,
                    Quantity = command.Quantity, IssueDocumentId = document.Id, IssueDocumentLineId = documentLine.Id, PreparedByUserId = user, PreparedAt = now, IsDirect = true,
                };
                data.Add(issueLine);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                await engine.PostAsync(document, await systemActor.GetUserIdAsync(ct).ConfigureAwait(false), ct).ConfigureAwait(false);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new DirectDutyIssued(issueLine.Id, indent.IndentNumber);
            },
            cancellationToken);
    }

    // ---- step 4: the Kote JCO counter-checks the issue ---------------------------------------------------------------------------

    public Task<string> VerifyIssueAsync(Guid issueLineId, VerifyDutyLineRequest command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var (line, indent) = await LoadLineAsync(issueLineId, ct).ConfigureAwait(false);
                await access.DemandAsync(PermissionCatalog.DutyVerify, indent.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(line.StatusCode == DutyIssueStatuses.Prepared, "duty.verify.stage", "Only a prepared issue line is counter-checked.");
                Guard.Rule(line.PreparedByUserId != user, "duty.verify.same_person", "The Kote JCO who verifies must be someone other than the Kote NCO who prepared the issue.");
                var document = Guard.Found(await transactions.FindDocumentAsync(line.IssueDocumentId, ct).ConfigureAwait(false), "Document", line.IssueDocumentId);
                var now = clock.UtcNow;
                if (!command.Approve)
                {
                    line.RejectReason = Guard.Required(command.Remarks, "Reason");
                    line.StatusCode = DutyIssueStatuses.Rejected;
                    line.VerifiedByUserId = null;
                    await CancelDraftAsync(document, $"Rejected by the Kote JCO: {line.RejectReason}", ct).ConfigureAwait(false);
                    await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                    return line.StatusCode;
                }

                var expected = await SerialNumberAsync(line.SerializedItemId, ct).ConfigureAwait(false);
                if (expected is not null)
                {
                    Guard.Rule(
                        string.Equals(expected, command.ScannedSerialNumber?.Trim(), StringComparison.OrdinalIgnoreCase), "duty.verify.serial_mismatch",
                        "The serial read from the item does not match the serial prepared against the indent.");
                }

                line.VerifiedByUserId = user;
                line.VerifiedAt = now;
                line.VerifyRemarks = Guard.Optional(command.Remarks);
                line.StatusCode = DutyIssueStatuses.Verified;
                await SubmitForPostingAsync(document, ct).ConfigureAwait(false);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return line.StatusCode == DutyIssueStatuses.Verified && document.StatusCode == DocumentStatuses.Submitted ? "VERIFIED-AWAITING-APPROVAL" : line.StatusCode;
            },
            cancellationToken);
    }

    // ---- step 5: the soldier acknowledges receipt --------------------------------------------------------------------------------

    /// <summary>
    /// Records the named soldier's receipt. The soldier acknowledges on their own account, or the Company Havildar (permission
    /// <c>duty.acknowledge</c>) records it at the counter; the Kote NCO who prepared the issue cannot, and nobody can record it twice.
    /// </summary>
    public Task AcknowledgeAsync(Guid issueLineId, AcknowledgeDutyRequest command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var (line, indent) = await LoadLineAsync(issueLineId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var (ownPerson, _) = await data.FindUserPersonAsync(user, ct).ConfigureAwait(false);
                if (ownPerson != line.PersonId)
                {
                    await access.DemandAsync(PermissionCatalog.DutyAcknowledge, indent.UnitId, ct).ConfigureAwait(false);
                }

                Guard.Rule(line.PreparedByUserId != user, "duty.ack.same_person", "The Kote NCO who prepared the issue cannot record the soldier's acknowledgement.");
                Guard.Rule(line.StatusCode is DutyIssueStatuses.Issued or DutyIssueStatuses.HandedOver or DutyIssueStatuses.ReturnPrepared, "duty.ack.stage",
                    "The soldier acknowledges only after the item is issued; the issue must be verified and posted first.");
                Guard.Rule(line.AcknowledgedAt is null, "duty.ack.duplicate", "The receipt has already been acknowledged.");
                line.AcknowledgedPersonId = line.PersonId;
                line.AcknowledgementRecordedByUserId = user;
                line.AcknowledgedAt = clock.UtcNow;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);
    }

    // ---- step 6: return at end of duty ---------------------------------------------------------------------------------------

    public Task<DutyReturnOutcome> PrepareReturnAsync(PrepareDutyReturn command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(ct => PrepareReturnCoreAsync(command, PermissionCatalog.DutyIssue, direct: false, ct), cancellationToken);
    }

    /// <summary>
    /// The Company NCO's takeback (<c>duty.direct</c>), only for an issue the Company NCO recorded directly: the same serial and condition
    /// checks as the ordinary return, then the <c>DUTY_IN</c> is posted at once. A wrong serial is refused and posts nothing.
    /// </summary>
    public Task<DutyReturnOutcome> DirectReturnAsync(DirectDutyReturn command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var outcome = await PrepareReturnCoreAsync(
                    new PrepareDutyReturn(command.IssueLineId, command.ReturnedSerialNumber, command.Quantity, command.ConditionCode, command.ConditionRemarks),
                    PermissionCatalog.DutyDirect, direct: true, ct).ConfigureAwait(false);
                if (!outcome.Accepted)
                {
                    return outcome;
                }

                var line = Guard.Found(await data.FindIssueLineAsync(command.IssueLineId, ct).ConfigureAwait(false), "Duty issue line", command.IssueLineId);
                var document = Guard.Found(await transactions.FindDocumentAsync(line.ReturnDocumentId!.Value, ct).ConfigureAwait(false), "Document", line.ReturnDocumentId.Value);
                await engine.PostAsync(document, await systemActor.GetUserIdAsync(ct).ConfigureAwait(false), ct).ConfigureAwait(false);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return outcome;
            },
            cancellationToken);
    }

    private async Task<DutyReturnOutcome> PrepareReturnCoreAsync(PrepareDutyReturn command, string permission, bool direct, CancellationToken ct)
    {
        var (line, indent) = await LoadLineAsync(command.IssueLineId, ct).ConfigureAwait(false);
        await access.DemandAsync(permission, indent.UnitId, ct).ConfigureAwait(false);
        Guard.Rule(indent.IsDirect == direct, "duty.return.route", direct
            ? "This item was issued against an indent: it is taken back at the Kote desk."
            : "This item was issued directly by the Company NCO: the Company NCO takes it back.");
        var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
        Guard.Rule(line.StatusCode != DutyIssueStatuses.Returned, "duty.return.duplicate", "This item has already been returned.");
        Guard.Rule(line.StatusCode != DutyIssueStatuses.ReturnPrepared, "duty.return.pending", "A return of this line is already waiting for the Kote JCO.");
        Guard.Rule(line.StatusCode is DutyIssueStatuses.Issued or DutyIssueStatuses.HandedOver, "duty.return.stage", "Only an item that is out on duty can be returned.");
        Guard.Rule(command.ConditionCode is ConditionServiceable or ConditionDefect, "duty.return.condition", "The condition must be SERVICEABLE or DEFECT_REPORTED.");
        var remarks = Guard.Optional(command.ConditionRemarks);
        Guard.Rule(command.ConditionCode != ConditionDefect || remarks is not null, "duty.return.defect_details", "Describe the damage or defect found on return.");

        var now = clock.UtcNow;
        if (line.SerializedItemId is { } issuedSerial)
        {
            var presented = Guard.Required(command.ReturnedSerialNumber, "Returned serial").Trim();
            var expected = await SerialNumberAsync(issuedSerial, ct).ConfigureAwait(false);
            if (!string.Equals(expected, presented, StringComparison.OrdinalIgnoreCase))
            {
                line.MismatchSerialNumber = presented;
                line.MismatchAt = now;
                line.MismatchByUserId = user;
                line.MismatchCount++;
                await NotifyAsync(
                    indent.UnitId, [KoteJcoRole], NotificationSeverities.Critical, $"Wrong serial returned: {indent.IndentNumber}",
                    $"Serial {presented} was presented for issued serial {expected}. The return was refused and nothing was posted.",
                    $"W2-MISMATCH:{line.Id}:{line.MismatchCount}", line.Id, ct).ConfigureAwait(false);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return new DutyReturnOutcome(false, "duty.return.wrong_serial", $"Serial {presented} is not the issued serial {expected}. The return is refused and has been reported to the Kote JCO.");
            }
        }

        var quantity = line.SerializedItemId is null ? command.Quantity ?? line.Quantity - line.ReturnedQuantity : 1;
        Guard.Rule(quantity > 0, "duty.return.quantity", "Give the quantity returned.");
        Guard.Rule(quantity <= line.Quantity - line.ReturnedQuantity, "duty.return.over", $"Only {line.Quantity - line.ReturnedQuantity} remain to be returned on this line.");
        var conditionId = await data.FindLookupValueIdAsync(LookupLists.ReturnCondition, command.ConditionCode, ct).ConfigureAwait(false);
        var issueDocument = Guard.Found(await transactions.FindDocumentAsync(line.IssueDocumentId, ct).ConfigureAwait(false), "Document", line.IssueDocumentId);
        var document = await documents.CreateDraftAsync(
            new CreateDocument(
                DocumentKinds.DutyIn, issueDocument.UnitId, now,
                [new DocumentLineInput(line.ItemTypeId, quantity, line.SerializedItemId, line.LotId, PersonId: line.PersonId, RelatedLineId: line.IssueDocumentLineId,
                    ReturnConditionValueId: conditionId, LineRemarks: remarks)],
                SourceReference: indent.IndentNumber, Remarks: $"Daily duty return against {indent.IndentNumber}"),
            user, ct).ConfigureAwait(false);
        await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
        var documentLine = (await transactions.GetLinesAsync(document.Id, ct).ConfigureAwait(false)).Single();
        await engine.ValidateAsync(document, ct).ConfigureAwait(false);
        line.ReturnDocumentId = document.Id;
        line.ReturnDocumentLineId = documentLine.Id;
        line.ReturnSerializedItemId = line.SerializedItemId;
        line.ReturnQuantity = quantity;
        line.ReturnedByUserId = user;
        line.ReturnedAt = now;
        line.ReturnVerifiedByUserId = null;
        line.ReturnVerifiedAt = null;
        line.ReturnConditionCode = command.ConditionCode;
        line.ConditionRemarks = remarks;
        line.StatusCode = DutyIssueStatuses.ReturnPrepared;
        await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
        return new DutyReturnOutcome(true, null, null);
    }

    public Task<string> VerifyReturnAsync(Guid issueLineId, VerifyDutyLineRequest command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var (line, indent) = await LoadLineAsync(issueLineId, ct).ConfigureAwait(false);
                await access.DemandAsync(PermissionCatalog.DutyVerify, indent.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(line.StatusCode == DutyIssueStatuses.ReturnPrepared && line.ReturnDocumentId is not null, "duty.verify.stage", "There is no prepared return to verify.");
                Guard.Rule(line.ReturnedByUserId != user, "duty.verify.same_person", "The Kote JCO who verifies a return must be someone other than the Kote NCO who received it.");
                var document = Guard.Found(await transactions.FindDocumentAsync(line.ReturnDocumentId!.Value, ct).ConfigureAwait(false), "Document", line.ReturnDocumentId.Value);
                if (!command.Approve)
                {
                    var reason = Guard.Required(command.Remarks, "Reason");
                    await CancelDraftAsync(document, $"Return refused by the Kote JCO: {reason}", ct).ConfigureAwait(false);
                    line.StatusCode = (await data.GetHandoversAsync(line.Id, ct).ConfigureAwait(false)).Count > 0 ? DutyIssueStatuses.HandedOver : DutyIssueStatuses.Issued;
                    line.ConditionRemarks = $"Return refused: {reason}";
                    ClearReturn(line);
                    await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                    return line.StatusCode;
                }

                if (line.SerializedItemId is not null)
                {
                    var expected = await SerialNumberAsync(line.SerializedItemId, ct).ConfigureAwait(false);
                    Guard.Rule(string.Equals(expected, command.ScannedSerialNumber?.Trim(), StringComparison.OrdinalIgnoreCase), "duty.verify.serial_mismatch",
                        "The serial read from the returned item does not match the issued serial.");
                }

                line.ReturnVerifiedByUserId = user;
                line.ReturnVerifiedAt = clock.UtcNow;
                await SubmitForPostingAsync(document, ct).ConfigureAwait(false);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return document.StatusCode == DocumentStatuses.Submitted ? "RETURN-AWAITING-APPROVAL" : line.StatusCode;
            },
            cancellationToken);
    }

    /// <summary>Reports the defect of a damaged return and opens the maintenance case, under the caller's own maintenance permission.</summary>
    public Task<Guid> ReportDefectAsync(ReportDutyDefect command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var (line, _) = await LoadLineAsync(command.IssueLineId, ct).ConfigureAwait(false);
                Guard.Rule(line.ReturnConditionCode == ConditionDefect && line.SerializedItemId is not null && line.ReturnDocumentLineId is not null, "duty.defect.not_damaged",
                    "Only a serialized item returned as damaged can be reported to maintenance.");
                Guard.Rule(line.DefectId is null, "duty.defect.exists", "A defect has already been reported for this return.");
                var defectId = await maintenance.ReportDefectAsync(
                    new ReportDefect(line.SerializedItemId!.Value, command.Description, clock.UtcNow, DefectSources.DutyReturn, line.ReturnDocumentLineId, DefectTypeValueId: command.DefectTypeValueId), ct)
                    .ConfigureAwait(false);
                await maintenance.OpenCaseAsync(line.SerializedItemId.Value, [defectId], ct).ConfigureAwait(false);
                line.DefectId = defectId;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return defectId;
            },
            cancellationToken);
    }

    // ---- special case: interim handover ---------------------------------------------------------------------------------------

    /// <summary>The soldier is transferred or sick mid-duty: custody passes to the Company Havildar. The item stays out and is not returned to the Kote.</summary>
    public Task<Guid> RecordHandoverAsync(RecordDutyHandover command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var (line, indent) = await LoadLineAsync(command.IssueLineId, ct).ConfigureAwait(false);
                await access.DemandAsync(PermissionCatalog.DutyIssue, indent.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(line.StatusCode is DutyIssueStatuses.Issued or DutyIssueStatuses.HandedOver, "duty.handover.stage", "Only an item that is out on duty can be handed over.");
                var holder = (await data.GetHandoversAsync(line.Id, ct).ConfigureAwait(false)).OrderByDescending(h => h.RecordedAt).FirstOrDefault()?.ToPersonId ?? line.PersonId;
                Guard.Found(await personnel.FindPersonAsync(command.ToPersonId, ct).ConfigureAwait(false), "Person", command.ToPersonId);
                Guard.Rule(command.ToPersonId != holder, "duty.handover.same_person", "The item is already in the custody of this person.");
                var now = clock.UtcNow;
                var at = (command.HandoverAt ?? now).ToUniversalTime();
                Guard.Rule(at <= now, "duty.handover.future", "The handover time cannot be in the future.");
                var handover = new DutyHandover
                {
                    IssueLineId = line.Id, SerializedItemId = line.SerializedItemId, LotId = line.LotId, FromPersonId = holder, ToPersonId = command.ToPersonId,
                    HandoverAt = at, Reason = Guard.Required(command.Reason, "Reason"), RecordedByUserId = user, RecordedAt = now,
                };
                data.Add(handover);
                line.StatusCode = DutyIssueStatuses.HandedOver;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return handover.Id;
            },
            cancellationToken);
    }

    public Task VerifyHandoverAsync(Guid handoverId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var handover = Guard.Found(await data.FindHandoverAsync(handoverId, ct).ConfigureAwait(false), "Handover", handoverId);
                var (_, indent) = await LoadLineAsync(handover.IssueLineId, ct).ConfigureAwait(false);
                await access.DemandAsync(PermissionCatalog.DutyVerify, indent.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(handover.VerifiedAt is null, "duty.handover.verified", "The handover is already verified.");
                Guard.Rule(handover.RecordedByUserId != user, "duty.handover.same_person", "The Kote JCO who verifies must be someone other than the Kote NCO who recorded the handover.");
                handover.VerifiedByUserId = user;
                handover.VerifiedAt = clock.UtcNow;
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    // ---- step 7: the Kote JCO closes the duty day ---------------------------------------------------------------------------------

    public Task<DutyDayCloseSheet> GetDayCloseSheetAsync(Guid unitId, DateOnly dutyDate, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                if (!await HoldsAsync(PermissionCatalog.DutySheetApprove, unitId, ct).ConfigureAwait(false))
                {
                    await access.DemandAsync(PermissionCatalog.DutyVerify, unitId, ct).ConfigureAwait(false);
                }

                await RunOverdueCoreAsync(unitId, ct).ConfigureAwait(false);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return await BuildSheetAsync(unitId, dutyDate, ct).ConfigureAwait(false);
            },
            cancellationToken);

    public Task<Guid> CloseDayAsync(CloseDutyDay command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                // The Kote JCO closes a duty day on the ordinary route; the Company JCO approves the company's consolidated day sheet.
                if (!await HoldsAsync(PermissionCatalog.DutySheetApprove, command.UnitId, ct).ConfigureAwait(false))
                {
                    await access.DemandAsync(PermissionCatalog.DutyVerify, command.UnitId, ct).ConfigureAwait(false);
                }

                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var today = await administration.GetLocalTodayAsync(clock, ct).ConfigureAwait(false);
                Guard.Rule(command.DutyDate <= today, "duty.dayclose.future", "A duty day cannot be closed before it has happened.");
                Guard.Rule(await data.FindDayCloseAsync(command.UnitId, command.DutyDate, ct).ConfigureAwait(false) is null, "duty.dayclose.closed", "This duty day is already closed.");
                var sheet = await BuildSheetAsync(command.UnitId, command.DutyDate, ct).ConfigureAwait(false);
                var chosen = command.Dispositions.GroupBy(d => d.IssueLineId).ToDictionary(g => g.Key, g => g.Last());
                var now = clock.UtcNow;
                var summary = new List<string>();
                var close = new DutyDayClose { UnitId = command.UnitId, DutyDate = command.DutyDate, ClosedByUserId = user, ClosedAt = now };
                data.Add(close);
                int returned = 0, outstanding = 0, handovers = 0, damaged = 0, exceptions = 0;
                foreach (var row in sheet.Lines)
                {
                    var view = row.Line;
                    Guard.Rule(row.BlockingReason is null, "duty.dayclose.blocked", $"{view.IndentNumber} / {view.SerialNumber ?? view.ItemName}: {row.BlockingReason}");
                    var line = Guard.Found(await data.FindIssueLineAsync(view.Id, ct).ConfigureAwait(false), "Issue line", view.Id);
                    var disposition = row.ProposedDisposition;
                    string? reason = null;
                    if (disposition is null)
                    {
                        Guard.Rule(chosen.TryGetValue(line.Id, out var pick), "duty.dayclose.disposition_required",
                            $"{view.IndentNumber} / {view.SerialNumber ?? view.ItemName} is still out: record a reason or open a discrepancy before closing the day.");
                        disposition = pick!.DispositionCode;
                        reason = Guard.Required(pick.Reason, "Reason");
                        Guard.Rule(disposition is DutyDispositions.OutstandingWithReason or DutyDispositions.Discrepancy, "duty.dayclose.disposition",
                            "An item still out can be closed only with a documented reason or a discrepancy.");
                        if (disposition == DutyDispositions.Discrepancy)
                        {
                            var discrepancy = await OpenDiscrepancyAsync(line, view, user, now, ct).ConfigureAwait(false);
                            line.DiscrepancyId = discrepancy.Id;
                            exceptions++;
                            summary.Add($"{view.IndentNumber} {view.SerialNumber ?? view.ItemName} ({view.PersonName}): discrepancy {discrepancy.DiscrepancyNumber} - {reason}");
                        }
                        else
                        {
                            summary.Add($"{view.IndentNumber} {view.SerialNumber ?? view.ItemName} ({view.PersonName}): outstanding - {reason}");
                        }
                    }
                    else if (row.TrainingContinuing)
                    {
                        reason = "Training custody continues; no return deadline is configured.";
                        summary.Add($"{view.IndentNumber} {view.SerialNumber ?? view.ItemName} ({view.PersonName}): {reason}");
                    }

                    line.DispositionCode = disposition;
                    line.DispositionReason = reason;
                    line.DayCloseId = close.Id;
                    switch (disposition)
                    {
                        case DutyDispositions.Returned: returned++; break;
                        case DutyDispositions.Damaged: damaged++; returned++; break;
                        case DutyDispositions.InterimHandover: handovers++; break;
                        default: outstanding++; break;
                    }
                }

                close.TotalIssueLines = sheet.Lines.Count;
                close.ReturnedLines = returned;
                close.OutstandingLines = outstanding;
                close.HandoverLines = handovers;
                close.DamagedLines = damaged;
                close.ExceptionCount = exceptions + outstanding;
                close.Summary = summary.Count == 0 && string.IsNullOrWhiteSpace(command.Remarks)
                    ? null
                    : string.Join(Environment.NewLine, summary.Append(string.IsNullOrWhiteSpace(command.Remarks) ? string.Empty : $"Remarks: {command.Remarks.Trim()}").Where(s => s.Length > 0));
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return close.Id;
            },
            cancellationToken);
    }

    /// <summary>
    /// Flags items not back by the cut-off and escalates them: the Kote JCO first, then the Company Commander, then the Quartermaster.
    /// The cut-off and both intervals are settings that the unit has not confirmed; with no cut-off configured nothing is flagged or sent.
    /// </summary>
    public Task<DutyEscalationResult> RunOverdueCheckAsync(Guid unitId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await access.DemandAsync(PermissionCatalog.DutyVerify, unitId, ct).ConfigureAwait(false);
                var result = await RunOverdueCoreAsync(unitId, ct).ConfigureAwait(false);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return result;
            },
            cancellationToken);

    // ---- internals ------------------------------------------------------------------------------------------------------------------

    private async Task<DutyEscalationResult> RunOverdueCoreAsync(Guid unitId, CancellationToken ct)
    {
        var cutoff = await CutoffAsync(ct).ConfigureAwait(false);
        if (cutoff is null)
        {
            return new DutyEscalationResult(false, 0, 0, 0, 0);
        }

        var now = clock.UtcNow;
        var offset = await administration.GetUtcOffsetAsync(ct).ConfigureAwait(false);
        var toCommander = await MinutesAsync(SettingKeys.DutyEscalateToCommanderMinutes, ct).ConfigureAwait(false);
        var toQuartermaster = await MinutesAsync(SettingKeys.DutyEscalateToQuartermasterMinutes, ct).ConfigureAwait(false);
        int overdue = 0, jco = 0, commander = 0, quartermaster = 0;
        foreach (var line in await data.GetDayCloseCandidatesAsync(unitId, ct).ConfigureAwait(false))
        {
            if (!DutyIssueStatuses.IsOut(line.StatusCode) || line.IssuedAt is not { } issuedAt)
            {
                continue;
            }

            var indent = await data.FindIndentAsync(line.IndentId, ct).ConfigureAwait(false);
            if (indent is null || indent.ActivityTypeCode == DutyActivityTypes.Training)
            {
                continue;
            }

            var dueUtc = DueAt(issuedAt, cutoff.Value, offset);
            if (now < dueUtc)
            {
                continue;
            }

            overdue++;
            var title = $"Not returned: {indent.IndentNumber}";
            var message = $"An item issued on {indent.IndentNumber} was not back by the cut-off ({cutoff.Value:HH\\:mm}).";
            if (await NotifyAsync(unitId, [KoteJcoRole], NotificationSeverities.Warning, title, message, $"W2-OVERDUE-JCO:{line.Id}", line.Id, ct).ConfigureAwait(false))
            {
                jco++;
            }

            if (toCommander is { } c && now >= dueUtc.AddMinutes(c)
                && await NotifyAsync(unitId, [CommanderRole], NotificationSeverities.Warning, title, message, $"W2-OVERDUE-CC:{line.Id}", line.Id, ct).ConfigureAwait(false))
            {
                commander++;
            }

            if (toQuartermaster is { } q && now >= dueUtc.AddMinutes(q)
                && await NotifyAsync(unitId, [QuartermasterRole], NotificationSeverities.Critical, title, message, $"W2-OVERDUE-QM:{line.Id}", line.Id, ct).ConfigureAwait(false))
            {
                quartermaster++;
            }
        }

        return new DutyEscalationResult(true, overdue, jco, commander, quartermaster);
    }

    /// <summary>The cut-off of the issue day; an item issued at or after the cut-off time is due at the next day's cut-off.</summary>
    internal static DateTime DueAt(DateTime issuedAtUtc, TimeOnly cutoff, TimeSpan offset) => DutyRules.DueAt(issuedAtUtc, cutoff, offset);

    private async Task<TimeOnly?> CutoffAsync(CancellationToken ct) =>
        DutyRules.ParseCutoff(await administration.GetSettingValueAsync(SettingKeys.DutyReturnCutoffTime, ct).ConfigureAwait(false));

    private async Task<int?> MinutesAsync(string key, CancellationToken ct) =>
        int.TryParse((await administration.GetSettingValueAsync(key, ct).ConfigureAwait(false))?.Trim(), out var minutes) && minutes >= 0 ? minutes : null;

    private async Task<DutyDayCloseSheet> BuildSheetAsync(Guid unitId, DateOnly dutyDate, CancellationToken ct)
    {
        var unit = Guard.Found(await organization.FindUnitAsync(unitId, ct).ConfigureAwait(false), "Unit", unitId);
        var candidates = await data.GetDayCloseCandidatesAsync(unitId, ct).ConfigureAwait(false);
        var views = (await data.ListIssueLinesAsync(unitId, null, null, ct).ConfigureAwait(false)).ToDictionary(v => v.Id);
        var offset = await administration.GetUtcOffsetAsync(ct).ConfigureAwait(false);
        var trainingDays = await MinutesAsync(SettingKeys.TrainingMaxCustodyDays, ct).ConfigureAwait(false);
        var now = clock.UtcNow;
        var rows = new List<DutyDayCloseLine>();
        foreach (var line in candidates)
        {
            var at = line.IssuedAt ?? line.PreparedAt;
            if (DateOnly.FromDateTime(at + offset) > dutyDate || !views.TryGetValue(line.Id, out var view))
            {
                continue;
            }

            var indent = await data.FindIndentAsync(line.IndentId, ct).ConfigureAwait(false);
            var training = indent?.ActivityTypeCode == DutyActivityTypes.Training;
            string? proposed = null;
            string? blocking = null;
            var needsReason = false;
            var continuing = false;
            switch (line.StatusCode)
            {
                case DutyIssueStatuses.Prepared:
                case DutyIssueStatuses.Verified:
                    blocking = line.StatusCode == DutyIssueStatuses.Prepared
                        ? "The prepared issue still has to be verified or rejected by the Kote JCO."
                        : "The verified issue is waiting for its approval before the stock moves.";
                    break;
                case DutyIssueStatuses.Returned when line.ReturnConditionCode == ConditionDefect:
                    proposed = DutyDispositions.Damaged;
                    blocking = line.DefectId is null ? "The damaged return has no defect reported to maintenance yet." : null;
                    break;
                case DutyIssueStatuses.Returned:
                    proposed = DutyDispositions.Returned;
                    break;
                case DutyIssueStatuses.HandedOver:
                    proposed = DutyDispositions.InterimHandover;
                    break;
                case DutyIssueStatuses.ReturnPrepared:
                    blocking = "A return is waiting for the Kote JCO's verification.";
                    break;
                default:
                    if (training && (trainingDays is null || line.IssuedAt is null || now < line.IssuedAt.Value.AddDays(trainingDays.Value)))
                    {
                        proposed = DutyDispositions.OutstandingWithReason;
                        continuing = true;
                    }
                    else
                    {
                        needsReason = true;
                    }

                    break;
            }

            rows.Add(new DutyDayCloseLine(view, proposed, blocking, needsReason, continuing));
        }

        var closed = await data.FindDayCloseAsync(unitId, dutyDate, ct).ConfigureAwait(false) is not null;
        return new DutyDayCloseSheet(
            unitId, unit.Name, dutyDate, await CutoffAsync(ct).ConfigureAwait(false) is not null, closed, await data.CountApprovedIndentsAsync(unitId, ct).ConfigureAwait(false),
            rows.Count(r => r.Line.IssuedAt is not null), rows.Count(r => r.Line.StatusCode == DutyIssueStatuses.Returned), rows.Count(r => r.Line.IssuedAt is not null && r.Line.AcknowledgedAt is null),
            rows.Count(r => DutyIssueStatuses.IsOut(r.Line.StatusCode)), rows.Count(r => r.Line.ReturnConditionCode == ConditionDefect),
            await data.CountOpenDutyDiscrepanciesAsync(unitId, ct).ConfigureAwait(false), 0, rows.Count(r => r.NeedsReason), rows.Count(r => r.BlockingReason is not null), rows);
    }

    private async Task<Discrepancy> OpenDiscrepancyAsync(DutyIssueLine line, DutyIssueLineView view, Guid user, DateTime now, CancellationToken ct)
    {
        var local = await administration.ToLocalDateAsync(now, ct).ConfigureAwait(false);
        var document = Guard.Found(await transactions.FindDocumentAsync(line.IssueDocumentId, ct).ConfigureAwait(false), "Document", line.IssueDocumentId);
        var discrepancy = new Discrepancy
        {
            DiscrepancyNumber = await numbers.NextAsync(RecordSeries.Discrepancy, local.Year, ct).ConfigureAwait(false),
            DiscrepancyTypeCode = line.SerializedItemId is null ? DiscrepancyTypes.QuantityShort : DiscrepancyTypes.MissingItem,
            UnitId = view.UnitId, StoreId = document.FromStoreId, ItemTypeId = line.ItemTypeId, SerializedItemId = line.SerializedItemId, LotId = line.LotId,
            QuantityDifference = -(line.Quantity - line.ReturnedQuantity), SourceCode = DiscrepancySources.DutyReturn, SourceDocumentLineId = line.IssueDocumentLineId,
            ResponsiblePersonId = line.PersonId, DetectedAt = now, RecordedByUserId = user,
        };
        data.Add(discrepancy);
        return discrepancy;
    }

    private async Task<(DutyIssueLine Line, DutyIndent Indent)> LoadLineAsync(Guid issueLineId, CancellationToken ct)
    {
        var line = Guard.Found(await data.FindIssueLineAsync(issueLineId, ct).ConfigureAwait(false), "Duty issue line", issueLineId);
        var indent = Guard.Found(await data.FindIndentAsync(line.IndentId, ct).ConfigureAwait(false), "Duty indent", line.IndentId);
        return (line, indent);
    }

    private async Task<string?> SerialNumberAsync(Guid? serializedItemId, CancellationToken ct) =>
        serializedItemId is { } id ? (await inventory.FindSerializedItemAsync(id, ct).ConfigureAwait(false))?.SerialNumber : null;

    internal static void ClearReturn(DutyIssueLine line)
    {
        line.ReturnDocumentId = null;
        line.ReturnDocumentLineId = null;
        line.ReturnSerializedItemId = null;
        line.ReturnQuantity = null;
        line.ReturnedByUserId = null;
        line.ReturnedAt = null;
        line.ReturnVerifiedByUserId = null;
        line.ReturnVerifiedAt = null;
        line.ReturnConditionCode = null;
    }

    /// <summary>Validates the draft once more and posts it; a controlled item (or any rule that applies) goes through the ordinary approval first.</summary>
    private async Task SubmitForPostingAsync(TransactionDocument document, CancellationToken ct)
    {
        await engine.ValidateAsync(document, ct).ConfigureAwait(false);
        var controlled = false;
        if (await administration.GetBooleanAsync(SettingKeys.ControlledItemSafeguards, true, ct).ConfigureAwait(false))
        {
            foreach (var line in await transactions.GetLinesAsync(document.Id, ct).ConfigureAwait(false))
            {
                controlled |= (await inventory.FindItemTypeAsync(line.ItemTypeId, ct).ConfigureAwait(false))!.IsControlled;
            }
        }

        var request = await approvals.SubmitAsync(
            new ApprovalSubmission(DocumentKinds.ActionCode(document.DocumentKindCode), ApprovalSubjects.Document, document.Id, document.DocumentNumber, document.UnitId, document.MakerUserId, controlled),
            ct).ConfigureAwait(false);
        document.SubmittedAt = clock.UtcNow;
        if (request is null)
        {
            await engine.PostAsync(document, await systemActor.GetUserIdAsync(ct).ConfigureAwait(false), ct).ConfigureAwait(false);
        }
        else
        {
            document.StatusCode = DocumentStatuses.Submitted;
            document.ApprovalRequestId = request.Id;
        }
    }

    private async Task CancelDraftAsync(TransactionDocument document, string reason, CancellationToken ct)
    {
        Guard.Rule(document.IsEditable, "trx.document.not_draft", "Only a draft document can be cancelled.");
        document.StatusCode = DocumentStatuses.Cancelled;
        document.Remarks = document.Remarks is null ? reason : $"{document.Remarks} | {reason}";
        foreach (var handler in documentHandlers)
        {
            await handler.OnCancelledAsync(document, ct).ConfigureAwait(false);
        }
    }

    private async Task CompleteIndentIfDoneAsync(DutyIndent indent, CancellationToken ct)
    {
        var lines = await data.GetIndentLinesAsync(indent.Id, ct).ConfigureAwait(false);
        if (lines.All(l => l.StatusCode != DutyIndentLineStatuses.Open))
        {
            indent.StatusCode = lines.Any(l => l.StatusCode == DutyIndentLineStatuses.Fulfilled) ? DutyIndentStatuses.Completed : DutyIndentStatuses.Cancelled;
            indent.CancelReason ??= indent.StatusCode == DutyIndentStatuses.Cancelled ? "All lines cancelled (no-show)." : null;
        }
    }

    private async Task<bool> HoldsAsync(string permission, Guid unitId, CancellationToken ct)
    {
        try
        {
            await access.DemandAsync(permission, unitId, ct).ConfigureAwait(false);
            return true;
        }
        catch (AccessDeniedException)
        {
            return false;
        }
    }

    /// <summary>Adds a notification once (by key) for the holders of the given roles in the unit; returns whether it was newly raised.</summary>
    private async Task<bool> NotifyAsync(
        Guid unitId, IReadOnlyList<string> roles, string severity, string title, string message, string dedupeKey, Guid subjectId, CancellationToken ct)
    {
        if (await data.NotificationExistsAsync(dedupeKey, ct).ConfigureAwait(false))
        {
            return false;
        }

        var today = await administration.GetLocalTodayAsync(clock, ct).ConfigureAwait(false);
        var recipients = new HashSet<Guid>();
        foreach (var role in roles)
        {
            recipients.UnionWith(await data.GetRoleHolderUserIdsAsync(role, unitId, today, ct).ConfigureAwait(false));
        }

        var notification = new Notification
        {
            NotificationTypeCode = NotificationTypes.DutyOutstanding, SeverityCode = severity, UnitId = unitId, Title = title, Message = message,
            SubjectType = ApprovalSubjects.DutyIndent, SubjectId = subjectId.ToString(), DedupeKey = dedupeKey, CreatedAt = clock.UtcNow,
        };
        data.Add(notification);
        foreach (var recipient in recipients)
        {
            data.Add(new NotificationRecipient { NotificationId = notification.Id, UserId = recipient });
        }

        return true;
    }
}

/// <summary>Cut-off arithmetic shared by the service and the read model. No cut-off is assumed: an unset or unreadable setting means none.</summary>
public static class DutyRules
{
    public static TimeOnly? ParseCutoff(string? raw) =>
        TimeOnly.TryParseExact(raw?.Trim(), "HH:mm", null, System.Globalization.DateTimeStyles.None, out var time) ? time : null;

    /// <summary>The cut-off of the issue day; an item issued at or after the cut-off time is due at the next day's cut-off.</summary>
    public static DateTime DueAt(DateTime issuedAtUtc, TimeOnly cutoff, TimeSpan offset)
    {
        var local = issuedAtUtc + offset;
        var day = local.Date;
        if (TimeOnly.FromTimeSpan(local.TimeOfDay) >= cutoff)
        {
            day = day.AddDays(1);
        }

        return day.Add(cutoff.ToTimeSpan()) - offset;
    }
}
