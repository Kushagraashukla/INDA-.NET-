using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Identity;
using Inventory.Application.Modules.Organization;
using Inventory.Domain.Modules.Ammunition;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Reconciliation;

namespace Inventory.Application.Modules.Ammunition;

/// <summary>
/// Ammunition Accounts: administrative accounting only. The six prescribed stages are real persisted transitions, each checked on the server for the
/// permission, the person (named receiving authority, maker-checker) and the state. The ledger is append-only; a correction is a new entry. A reconciliation
/// difference raises a W7 discrepancy through the existing reconciliation records at the moment it is recorded - it is never adjusted away.
/// </summary>
public sealed class AmmunitionService(
    IAmmunitionData data,
    IIdentityData identity,
    IOrganizationData organization,
    IAdministrationReader administration,
    IAccessControl access,
    IRecordNumbers numbers,
    IClock clock,
    IUnitOfWork unitOfWork)
{
    // =================================================================================================================================
    // stage 1 - training authority
    // =================================================================================================================================

    public Task<Guid> SubmitRequirementAsync(SubmitRequirement command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await access.DemandAsync(PermissionCatalog.AmmunitionRequire, command.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                await ValidateRequirementAsync(command, user, ct, skipDuplicate: false).ConfigureAwait(false);
                var now = clock.UtcNow;
                var requirement = new AmmunitionRequirement
                {
                    RequirementNumber = await data.NextNumberAsync("AMR", now.Year, ct).ConfigureAwait(false),
                    UnitId = command.UnitId,
                    ItemTypeId = command.ItemTypeId,
                    Quantity = command.Quantity,
                    Purpose = Guard.Required(command.Purpose, "Purpose"),
                    ActivityDate = command.ActivityDate,
                    AuthorityReference = Guard.Required(command.AuthorityReference, "Expenditure authority reference"),
                    SubmittedByUserId = user,
                    SubmittedAt = now,
                    ReceivingAuthorityUserId = command.ReceivingAuthorityUserId,
                };
                data.Add(requirement);
                AddDocuments(AmmunitionDocumentOwners.Requirement, requirement.Id, command.Documents, user, now);
                Log(requirement.UnitId, requirement.Id, null, null, "SUBMITTED", null, requirement.StatusCode, user, $"{requirement.Quantity} round(s), authority {requirement.AuthorityReference}");
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return requirement.Id;
            },
            cancellationToken);
    }

    /// <summary>The training authority corrects a returned requirement and sends it again. The first submission, the return and its reason stay in the history.</summary>
    public Task ResubmitRequirementAsync(Guid requirementId, SubmitRequirement command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var requirement = await LoadAsync(requirementId, ct).ConfigureAwait(false);
                await access.DemandAsync(PermissionCatalog.AmmunitionRequire, requirement.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(requirement.SubmittedByUserId == user, "amm.requirement.not_yours", "Only the training authority who submitted the requirement can correct it.");
                Guard.Rule(requirement.StatusCode == AmmunitionRequirementStatuses.Returned, "amm.requirement.state", "Only a returned requirement can be corrected and sent again.");
                await ValidateRequirementAsync(command with { UnitId = requirement.UnitId }, user, ct, skipDuplicate: true).ConfigureAwait(false);
                var now = clock.UtcNow;
                requirement.ItemTypeId = command.ItemTypeId;
                requirement.Quantity = command.Quantity;
                requirement.Purpose = Guard.Required(command.Purpose, "Purpose");
                requirement.ActivityDate = command.ActivityDate;
                requirement.AuthorityReference = Guard.Required(command.AuthorityReference, "Expenditure authority reference");
                requirement.ReceivingAuthorityUserId = command.ReceivingAuthorityUserId;
                requirement.StatusCode = AmmunitionRequirementStatuses.Submitted;
                requirement.SubmissionCount++;
                requirement.SubmittedAt = now;
                requirement.DecisionRemarks = null;
                AddDocuments(AmmunitionDocumentOwners.Requirement, requirement.Id, command.Documents, user, now);
                Log(requirement.UnitId, requirement.Id, null, null, "RESUBMITTED", AmmunitionRequirementStatuses.Returned, requirement.StatusCode, user, $"Submission {requirement.SubmissionCount}");
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return 0;
            },
            cancellationToken);
    }

    public Task CancelRequirementAsync(Guid requirementId, string reason, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var requirement = await LoadAsync(requirementId, ct).ConfigureAwait(false);
                await access.DemandAsync(PermissionCatalog.AmmunitionRequire, requirement.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(requirement.SubmittedByUserId == user, "amm.requirement.not_yours", "Only the training authority who submitted the requirement can withdraw it.");
                Guard.Rule(requirement.StatusCode is AmmunitionRequirementStatuses.Submitted or AmmunitionRequirementStatuses.Returned, "amm.requirement.state", "A requirement can be withdrawn only before it is approved.");
                var previous = requirement.StatusCode;
                requirement.StatusCode = AmmunitionRequirementStatuses.Cancelled;
                Log(requirement.UnitId, requirement.Id, null, null, "CANCELLED", previous, requirement.StatusCode, user, Guard.Required(reason, "Reason"));
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return 0;
            },
            cancellationToken);

    private async Task ValidateRequirementAsync(SubmitRequirement command, Guid user, CancellationToken ct, bool skipDuplicate)
    {
        Guard.Rule(command.Quantity > 0, "amm.quantity", "The quantity must be more than zero.");
        Guard.Required(command.Purpose, "Purpose");
        var authority = Guard.Required(command.AuthorityReference, "Expenditure authority reference");
        Guard.Rule(await data.IsAmmunitionTypeAsync(command.ItemTypeId, await AmmunitionTypeRules.CategoryCodesAsync(administration, ct).ConfigureAwait(false), ct).ConfigureAwait(false), "amm.type", "Choose an ammunition item type.");
        RequireDocuments(command.Documents);
        var today = await administration.GetLocalTodayAsync(clock, ct).ConfigureAwait(false);
        Guard.Rule(command.ReceivingAuthorityUserId != user, "amm.receiving.self", "The receiving authority must be a different person from the training authority.");
        Guard.Rule(await HoldsAsync(command.ReceivingAuthorityUserId, PermissionCatalog.AmmunitionReceive, command.UnitId, today, ct).ConfigureAwait(false),
            "amm.receiving.invalid", "Choose a receiving authority who can acknowledge ammunition for this unit.");
        if (!skipDuplicate)
        {
            Guard.Rule(!await data.OpenDuplicateRequirementExistsAsync(command.UnitId, command.ItemTypeId, authority, command.ActivityDate, command.Quantity, user, ct).ConfigureAwait(false),
                "amm.requirement.duplicate", "This requirement has already been submitted and is still open.");
        }
    }

    // =================================================================================================================================
    // stage 2 - company commander
    // =================================================================================================================================

    public Task ApproveAsync(Guid requirementId, string? remarks, CancellationToken cancellationToken) => DecideAsync(requirementId, "APPROVED", Guard.Optional(remarks), cancellationToken);

    public Task ReturnAsync(Guid requirementId, string reason, CancellationToken cancellationToken) => DecideAsync(requirementId, "RETURNED", Guard.Required(reason, "Reason for returning the requirement"), cancellationToken);

    private Task DecideAsync(Guid requirementId, string decision, string? remarks, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var requirement = await LoadAsync(requirementId, ct).ConfigureAwait(false);
                await access.DemandAsync(PermissionCatalog.AmmunitionApprove, requirement.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(user != requirement.SubmittedByUserId, "amm.approve.self", "The person who submitted the requirement cannot sign it off.");
                Guard.Rule(requirement.StatusCode == AmmunitionRequirementStatuses.Submitted, "amm.approve.state", "This requirement is not waiting for sign-off.");
                var now = clock.UtcNow;
                data.Add(new AmmunitionApproval
                {
                    RequirementId = requirement.Id, DecisionCode = decision, DecidedByUserId = user, DecidedAt = now, Remarks = remarks,
                    AuthorityReference = requirement.AuthorityReference, SubmissionNo = requirement.SubmissionCount,
                });
                var previous = requirement.StatusCode;
                requirement.StatusCode = decision == "APPROVED" ? AmmunitionRequirementStatuses.Approved : AmmunitionRequirementStatuses.Returned;
                requirement.DecisionRemarks = remarks;
                Log(requirement.UnitId, requirement.Id, null, null, decision, previous, requirement.StatusCode, user, remarks);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return 0;
            },
            cancellationToken);

    // =================================================================================================================================
    // stage 3 - ammunition custodian: issue
    // =================================================================================================================================

    public Task<Guid> IssueAsync(IssueRounds command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var requirement = await LoadAsync(command.RequirementId, ct).ConfigureAwait(false);
                await access.DemandAsync(PermissionCatalog.AmmunitionAccount, requirement.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(requirement.StatusCode == AmmunitionRequirementStatuses.Approved, "amm.issue.not_approved", "The requirement has not been approved by the Company Commander, so nothing can be issued.");
                var account = Guard.Found(await data.FindAccountAsync(command.AccountId, ct).ConfigureAwait(false), "Ammunition account", command.AccountId);
                Guard.Rule(account.IsActive && account.UnitId == requirement.UnitId && account.ItemTypeId == requirement.ItemTypeId, "amm.issue.account", "That account is not the account of this ammunition type for the unit.");
                Guard.Rule(command.Quantity > 0 && command.Quantity <= requirement.Quantity, "amm.issue.quantity", $"The quantity issued must be between 1 and the authorised {requirement.Quantity}.");
                var balance = await data.BalanceAsync(account.Id, ct).ConfigureAwait(false);
                Guard.Rule(command.Quantity <= balance, "amm.balance.insufficient", $"The account holds {balance} round(s); {command.Quantity} cannot be issued.");
                var now = clock.UtcNow;
                var entry = NewEntry(await data.NextNumberAsync("AIV", now.Year, ct).ConfigureAwait(false), account.Id, AmmunitionEntryKinds.Issue, command.Quantity,
                    requirement.AuthorityReference, Guard.Optional(command.Remarks), user, now);
                entry.RequirementId = requirement.Id;
                data.Add(entry);
                AddDocuments(AmmunitionDocumentOwners.Issue, entry.Id, command.Documents, user, now);
                requirement.AccountId = account.Id;
                requirement.StatusCode = AmmunitionRequirementStatuses.Issued;
                Log(requirement.UnitId, requirement.Id, account.Id, null, "ISSUED", AmmunitionRequirementStatuses.Approved, requirement.StatusCode, user,
                    $"Issue voucher {entry.EntryNumber}: {entry.Quantity} round(s) from {account.AccountNumber} under {requirement.AuthorityReference}");
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return entry.Id;
            },
            cancellationToken);
    }

    // =================================================================================================================================
    // stage 4 - receiving authority
    // =================================================================================================================================

    public Task AcknowledgeAsync(Guid requirementId, int quantityReceived, string? remarks, IReadOnlyList<AmmDocumentInput>? documents, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var requirement = await LoadAsync(requirementId, ct).ConfigureAwait(false);
                await access.DemandAsync(PermissionCatalog.AmmunitionReceive, requirement.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(user == requirement.ReceivingAuthorityUserId, "amm.ack.not_receiver", "This issue is to be acknowledged by the receiving authority named on the requirement.");
                Guard.Rule(requirement.StatusCode == AmmunitionRequirementStatuses.Issued, "amm.ack.state", requirement.StatusCode == AmmunitionRequirementStatuses.Acknowledged
                    ? "This issue has already been acknowledged." : "There is no issue waiting for acknowledgement.");
                var issue = Guard.Found(await data.FindEntryOfRequirementAsync(requirement.Id, AmmunitionEntryKinds.Issue, ct).ConfigureAwait(false), "Issue entry", requirement.Id);
                Guard.Rule(issue.RecordedByUserId != user, "amm.ack.self", "The custodian who made the issue entry cannot acknowledge it.");
                Guard.Rule(quantityReceived == issue.Quantity, "amm.ack.quantity", $"The issue entry is for {issue.Quantity} round(s). Do not acknowledge a different quantity: tell the custodian so the entry can be corrected.");
                var now = clock.UtcNow;
                var ack = new AmmunitionAcknowledgement
                {
                    RequirementId = requirement.Id, IssueEntryId = issue.Id, AcknowledgedByUserId = user, AcknowledgedAt = now, QuantityReceived = quantityReceived, Remarks = Guard.Optional(remarks),
                };
                data.Add(ack);
                AddDocuments(AmmunitionDocumentOwners.Acknowledgement, ack.Id, documents, user, now);
                requirement.StatusCode = AmmunitionRequirementStatuses.Acknowledged;
                Log(requirement.UnitId, requirement.Id, requirement.AccountId, null, "ACKNOWLEDGED", AmmunitionRequirementStatuses.Issued, requirement.StatusCode, user, $"{issue.EntryNumber}: {quantityReceived} round(s) received");
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return 0;
            },
            cancellationToken);

    // =================================================================================================================================
    // stage 5 - ammunition custodian: expenditure and unexpended return
    // =================================================================================================================================

    public Task RecordPostActivityAsync(PostActivity command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var requirement = await LoadAsync(command.RequirementId, ct).ConfigureAwait(false);
                await access.DemandAsync(PermissionCatalog.AmmunitionAccount, requirement.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(requirement.StatusCode == AmmunitionRequirementStatuses.Acknowledged, "amm.post.state",
                    requirement.StatusCode == AmmunitionRequirementStatuses.Accounted ? "The expenditure and return of this issue are already recorded." : "The issue must be acknowledged by the receiving authority first.");
                var issue = Guard.Found(await data.FindEntryOfRequirementAsync(requirement.Id, AmmunitionEntryKinds.Issue, ct).ConfigureAwait(false), "Issue entry", requirement.Id);
                Guard.Rule(command.Expended >= 0 && command.Returned >= 0, "amm.post.negative", "Expended and returned quantities cannot be negative.");
                Guard.Rule(command.Expended + command.Returned > 0, "amm.post.empty", "Record the rounds expended and/or the rounds returned.");
                Guard.Rule(command.Expended + command.Returned <= issue.Quantity, "amm.post.exceeds_issue", $"Expended plus returned ({command.Expended + command.Returned}) is more than the {issue.Quantity} round(s) issued.");
                RequireDocuments(command.Documents);
                var now = clock.UtcNow;
                foreach (var (kind, quantity, prefix) in new[] { (AmmunitionEntryKinds.Expenditure, command.Expended, "AEX"), (AmmunitionEntryKinds.Return, command.Returned, "ARN") })
                {
                    if (quantity == 0)
                    {
                        continue;
                    }

                    var entry = NewEntry(await data.NextNumberAsync(prefix, now.Year, ct).ConfigureAwait(false), issue.AccountId, kind, quantity, requirement.AuthorityReference, Guard.Optional(command.Remarks), user, now);
                    entry.RequirementId = requirement.Id;
                    entry.IssueEntryId = issue.Id;
                    data.Add(entry);
                    AddDocuments(AmmunitionDocumentOwners.PostActivity, entry.Id, command.Documents, user, now);
                }

                requirement.StatusCode = AmmunitionRequirementStatuses.Accounted;
                Log(requirement.UnitId, requirement.Id, requirement.AccountId, null, "ACCOUNTED", AmmunitionRequirementStatuses.Acknowledged, requirement.StatusCode, user,
                    $"Issued {issue.Quantity}, expended {command.Expended}, returned {command.Returned}, not accounted for {issue.Quantity - command.Expended - command.Returned}");
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return 0;
            },
            cancellationToken);
    }

    // =================================================================================================================================
    // account keeping (custodian): accounts, receipts and transfers
    // =================================================================================================================================

    public Task<Guid> CreateAccountAsync(Guid unitId, Guid itemTypeId, string? lotReference, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await access.DemandAsync(PermissionCatalog.AmmunitionAccount, unitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(await data.IsAmmunitionTypeAsync(itemTypeId, await AmmunitionTypeRules.CategoryCodesAsync(administration, ct).ConfigureAwait(false), ct).ConfigureAwait(false), "amm.type", "Choose an ammunition item type.");
                var lot = Guard.Optional(lotReference) ?? string.Empty;
                Guard.Rule(await data.FindAccountByKeyAsync(unitId, itemTypeId, lot, ct).ConfigureAwait(false) is null, "amm.account.duplicate", "This unit already has an account for that ammunition type and lot.");
                var now = clock.UtcNow;
                var account = new AmmunitionAccount
                {
                    AccountNumber = await data.NextNumberAsync("AAC", now.Year, ct).ConfigureAwait(false), UnitId = unitId, ItemTypeId = itemTypeId, LotReference = lot, CreatedAt = now, CreatedByUserId = user,
                };
                data.Add(account);
                Log(unitId, null, account.Id, null, "ACCOUNT_OPENED", null, null, user, account.AccountNumber);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return account.Id;
            },
            cancellationToken);

    public Task<Guid> RecordReceiptAsync(RecordReceipt command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var account = Guard.Found(await data.FindAccountAsync(command.AccountId, ct).ConfigureAwait(false), "Ammunition account", command.AccountId);
                await access.DemandAsync(PermissionCatalog.AmmunitionAccount, account.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(account.IsActive, "amm.account.inactive", "That account is closed.");
                Guard.Rule(command.Quantity > 0, "amm.quantity", "The quantity must be more than zero.");
                RequireDocuments(command.Documents);
                var now = clock.UtcNow;
                var entry = NewEntry(await data.NextNumberAsync("ARC", now.Year, ct).ConfigureAwait(false), account.Id, AmmunitionEntryKinds.Receipt, command.Quantity,
                    Guard.Required(command.AuthorityReference, "Receipt voucher / authority reference"), Guard.Optional(command.Remarks), user, now);
                data.Add(entry);
                AddDocuments(AmmunitionDocumentOwners.Receipt, entry.Id, command.Documents, user, now);
                Log(account.UnitId, null, account.Id, null, "RECEIPT", null, null, user, $"{entry.EntryNumber}: {entry.Quantity} round(s) under {entry.AuthorityReference}");
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return entry.Id;
            },
            cancellationToken);
    }

    /// <summary>Moves rounds between two accounts of the same ammunition type: one entry out of the first and one into the second, joined by a transfer reference.</summary>
    public Task<string> RecordTransferAsync(RecordTransfer command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var from = Guard.Found(await data.FindAccountAsync(command.FromAccountId, ct).ConfigureAwait(false), "Ammunition account", command.FromAccountId);
                var to = Guard.Found(await data.FindAccountAsync(command.ToAccountId, ct).ConfigureAwait(false), "Ammunition account", command.ToAccountId);
                await access.DemandAsync(PermissionCatalog.AmmunitionAccount, from.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(from.Id != to.Id, "amm.transfer.same", "Choose two different accounts.");
                Guard.Rule(from.IsActive && to.IsActive, "amm.account.inactive", "A closed account cannot take part in a transfer.");
                Guard.Rule(from.ItemTypeId == to.ItemTypeId, "amm.transfer.type", "Rounds can only be transferred between accounts of the same ammunition type.");
                Guard.Rule(command.Quantity > 0, "amm.quantity", "The quantity must be more than zero.");
                Guard.Rule(command.Quantity <= await data.BalanceAsync(from.Id, ct).ConfigureAwait(false), "amm.balance.insufficient", "The account does not hold that many rounds.");
                RequireDocuments(command.Documents);
                var now = clock.UtcNow;
                var reference = await data.NextNumberAsync("ATR", now.Year, ct).ConfigureAwait(false);
                var authority = Guard.Required(command.AuthorityReference, "Transfer order / authority reference");
                var outEntry = NewEntry(await data.NextNumberAsync("ATO", now.Year, ct).ConfigureAwait(false), from.Id, AmmunitionEntryKinds.TransferOut, command.Quantity, authority, Guard.Optional(command.Remarks), user, now);
                outEntry.TransferReference = reference;
                data.Add(outEntry);
                var inEntry = NewEntry(await data.NextNumberAsync("ATI", now.Year, ct).ConfigureAwait(false), to.Id, AmmunitionEntryKinds.TransferIn, command.Quantity, authority, Guard.Optional(command.Remarks), user, now);
                inEntry.TransferReference = reference;
                data.Add(inEntry);
                AddDocuments(AmmunitionDocumentOwners.Transfer, outEntry.Id, command.Documents, user, now);
                Log(from.UnitId, null, from.Id, null, "TRANSFER_OUT", null, null, user, $"{reference}: {command.Quantity} round(s) to {to.AccountNumber}");
                Log(to.UnitId, null, to.Id, null, "TRANSFER_IN", null, null, user, $"{reference}: {command.Quantity} round(s) from {from.AccountNumber}");
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return reference;
            },
            cancellationToken);
    }

    // =================================================================================================================================
    // stage 6 - reconciliation: custodian declares, quartermaster compares (W7 on any difference), independent check completes
    // =================================================================================================================================

    public Task<Guid> DeclareBalanceAsync(DeclareBalance command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var account = Guard.Found(await data.FindAccountAsync(command.AccountId, ct).ConfigureAwait(false), "Ammunition account", command.AccountId);
                await access.DemandAsync(PermissionCatalog.AmmunitionAccount, account.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(command.DeclaredBalance >= 0, "amm.quantity", "The balance cannot be negative.");
                Guard.Rule(command.PeriodTo >= command.PeriodFrom, "amm.period", "The period cannot end before it starts.");
                RequireDocuments(command.Documents);
                var open = await data.OpenRequirementsOfAccountAsync(account.Id, ct).ConfigureAwait(false);
                var incomplete = open.Where(r => r.StatusCode is AmmunitionRequirementStatuses.Issued or AmmunitionRequirementStatuses.Acknowledged).Select(r => r.RequirementNumber).OrderBy(n => n).ToList();
                Guard.Rule(incomplete.Count == 0, "amm.recon.incomplete", $"Records are incomplete: {string.Join(", ", incomplete)} not yet acknowledged or accounted. Complete them before reconciling.");
                var openW7 = await data.OpenDiscrepancyOfAccountAsync(account.Id, ct).ConfigureAwait(false);
                Guard.Rule(openW7 is null, "amm.recon.w7_open", $"W7 discrepancy {openW7} for this account is still unresolved. Resolve it before reconciling again.");
                var now = clock.UtcNow;
                var reconciliation = new AmmunitionReconciliation
                {
                    ReconciliationNumber = await data.NextNumberAsync("ARE", now.Year, ct).ConfigureAwait(false), AccountId = account.Id, UnitId = account.UnitId,
                    PeriodFrom = command.PeriodFrom, PeriodTo = command.PeriodTo, CustodianUserId = user, DeclaredBalance = command.DeclaredBalance,
                    DeclaredRemarks = Guard.Optional(command.Remarks), DeclaredAt = now,
                };
                data.Add(reconciliation);
                foreach (var requirement in open.Where(r => r.StatusCode == AmmunitionRequirementStatuses.Accounted))
                {
                    requirement.ReconciliationId = reconciliation.Id;
                }

                AddDocuments(AmmunitionDocumentOwners.Reconciliation, reconciliation.Id, command.Documents, user, now);
                Log(account.UnitId, null, account.Id, reconciliation.Id, "BALANCE_DECLARED", null, reconciliation.StatusCode, user, $"{reconciliation.ReconciliationNumber}: declared {command.DeclaredBalance} round(s)");
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return reconciliation.Id;
            },
            cancellationToken);
    }

    /// <summary>The Quartermaster's comparison. Any difference - in the balance or in rounds the activity does not explain - raises W7 now and the reconciliation cannot be completed.</summary>
    public Task<string> CompareAsync(Guid reconciliationId, string? remarks, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var reconciliation = await LoadReconciliationAsync(reconciliationId, ct).ConfigureAwait(false);
                await access.DemandAsync(PermissionCatalog.AmmunitionReconcile, reconciliation.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(reconciliation.StatusCode == AmmunitionReconciliationStatuses.Declared, "amm.recon.state", "This reconciliation is not waiting for the Quartermaster's comparison.");
                Guard.Rule(user != reconciliation.CustodianUserId, "amm.recon.self", "The custodian cannot compare their own declaration.");
                var open = await data.OpenRequirementsOfAccountAsync(reconciliation.AccountId, ct).ConfigureAwait(false);
                var incomplete = open.Where(r => r.StatusCode is AmmunitionRequirementStatuses.Issued or AmmunitionRequirementStatuses.Acknowledged).Select(r => r.RequirementNumber).Order().ToList();
                Guard.Rule(incomplete.Count == 0, "amm.recon.incomplete", $"Records are incomplete: {string.Join(", ", incomplete)}.");
                var book = await data.BalanceAsync(reconciliation.AccountId, ct).ConfigureAwait(false);
                var unaccounted = 0;
                foreach (var requirement in open.Where(r => r.ReconciliationId == reconciliation.Id))
                {
                    var issued = await data.SumEntriesAsync(requirement.Id, AmmunitionEntryKinds.Issue, ct).ConfigureAwait(false);
                    unaccounted += issued - await data.SumEntriesAsync(requirement.Id, AmmunitionEntryKinds.Expenditure, ct).ConfigureAwait(false)
                        - await data.SumEntriesAsync(requirement.Id, AmmunitionEntryKinds.Return, ct).ConfigureAwait(false);
                }

                var now = clock.UtcNow;
                reconciliation.QuartermasterUserId = user;
                reconciliation.BookBalance = book;
                reconciliation.UnaccountedRounds = unaccounted;
                reconciliation.BalanceDifference = reconciliation.DeclaredBalance - book;
                reconciliation.ComparisonRemarks = Guard.Optional(remarks);
                reconciliation.ComparedAt = now;
                var previous = reconciliation.StatusCode;
                if (reconciliation.BalanceDifference == 0 && unaccounted == 0)
                {
                    reconciliation.StatusCode = AmmunitionReconciliationStatuses.Matched;
                    Log(reconciliation.UnitId, null, reconciliation.AccountId, reconciliation.Id, "COMPARED_MATCHED", previous, reconciliation.StatusCode, user, $"Book {book} = declared {reconciliation.DeclaredBalance}; nothing unaccounted");
                }
                else
                {
                    await EscalateAsync(reconciliation, user, now, $"declared {reconciliation.DeclaredBalance}, book {book}, rounds issued but not accounted for {unaccounted}", (reconciliation.BalanceDifference ?? 0) - unaccounted, ct).ConfigureAwait(false);
                }

                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return reconciliation.StatusCode;
            },
            cancellationToken);

    /// <summary>The independent check by a designated authority who is neither the Quartermaster nor the custodian. A balance that differs from the books is a difference too and raises W7.</summary>
    public Task<string> CheckAsync(Guid reconciliationId, int checkedBalance, string? remarks, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var reconciliation = await LoadReconciliationAsync(reconciliationId, ct).ConfigureAwait(false);
                await access.DemandAsync(PermissionCatalog.AmmunitionVerify, reconciliation.UnitId, ct).ConfigureAwait(false);
                var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                Guard.Rule(reconciliation.StatusCode == AmmunitionReconciliationStatuses.Matched, "amm.check.state",
                    reconciliation.StatusCode == AmmunitionReconciliationStatuses.Escalated ? "This reconciliation found a difference and is with W7. It cannot be completed by a check." : "This reconciliation is not waiting for the independent check.");
                Guard.Rule(user != reconciliation.QuartermasterUserId && user != reconciliation.CustodianUserId, "amm.check.independent", "The independent check must be made by someone other than the Quartermaster and the custodian.");
                Guard.Rule(checkedBalance >= 0, "amm.quantity", "The balance cannot be negative.");
                var now = clock.UtcNow;
                data.Add(new AmmunitionIndependentCheck { ReconciliationId = reconciliation.Id, CheckedByUserId = user, CheckedAt = now, CheckedBalance = checkedBalance, Remarks = Guard.Optional(remarks) });
                var previous = reconciliation.StatusCode;
                if (checkedBalance != reconciliation.BookBalance)
                {
                    await EscalateAsync(reconciliation, user, now, $"independent check found {checkedBalance}, book {reconciliation.BookBalance}", checkedBalance - (reconciliation.BookBalance ?? 0), ct).ConfigureAwait(false);
                }
                else
                {
                    reconciliation.StatusCode = AmmunitionReconciliationStatuses.Completed;
                    reconciliation.CompletedAt = now;
                    foreach (var requirement in await data.OpenRequirementsOfAccountAsync(reconciliation.AccountId, ct).ConfigureAwait(false))
                    {
                        if (requirement.ReconciliationId == reconciliation.Id && requirement.StatusCode == AmmunitionRequirementStatuses.Accounted)
                        {
                            requirement.StatusCode = AmmunitionRequirementStatuses.Reconciled;
                            requirement.CompletedAt = now;
                            Log(requirement.UnitId, requirement.Id, requirement.AccountId, reconciliation.Id, "RECONCILED", AmmunitionRequirementStatuses.Accounted, requirement.StatusCode, user, reconciliation.ReconciliationNumber);
                        }
                    }

                    Log(reconciliation.UnitId, null, reconciliation.AccountId, reconciliation.Id, "CHECKED_COMPLETED", previous, reconciliation.StatusCode, user, $"Independent check agrees: {checkedBalance} round(s)");
                }

                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return reconciliation.StatusCode;
            },
            cancellationToken);

    /// <summary>Raises the W7 discrepancy through the existing reconciliation records and freezes this reconciliation as ESCALATED. Balances are never adjusted here.</summary>
    private async Task EscalateAsync(AmmunitionReconciliation reconciliation, Guid user, DateTime now, string what, int signedDifference, CancellationToken ct)
    {
        var account = Guard.Found(await data.FindAccountAsync(reconciliation.AccountId, ct).ConfigureAwait(false), "Ammunition account", reconciliation.AccountId);
        var discrepancy = new Discrepancy
        {
            DiscrepancyNumber = await numbers.NextAsync(RecordSeries.Discrepancy, now.Year, ct).ConfigureAwait(false),
            DiscrepancyTypeCode = signedDifference < 0 ? DiscrepancyTypes.QuantityShort : signedDifference > 0 ? DiscrepancyTypes.QuantityExcess : DiscrepancyTypes.Other,
            UnitId = reconciliation.UnitId,
            ItemTypeId = account.ItemTypeId,
            QuantityDifference = signedDifference,
            SourceCode = DiscrepancySources.Other,
            DetectedAt = now,
            RecordedByUserId = user,
        };
        data.Add(discrepancy);
        data.Add(new DiscrepancyNote
        {
            DiscrepancyId = discrepancy.Id, NotedAt = now, RecordedByUserId = user,
            NoteText = $"Ammunition account {account.AccountNumber}, reconciliation {reconciliation.ReconciliationNumber} ({reconciliation.PeriodFrom:yyyy-MM-dd} to {reconciliation.PeriodTo:yyyy-MM-dd}): {what}.",
        });
        var previous = reconciliation.StatusCode;
        reconciliation.DiscrepancyId = discrepancy.Id;
        reconciliation.StatusCode = AmmunitionReconciliationStatuses.Escalated;
        Log(reconciliation.UnitId, null, reconciliation.AccountId, reconciliation.Id, "W7_RAISED", previous, reconciliation.StatusCode, user, $"{discrepancy.DiscrepancyNumber}: {what}");
    }

    // =================================================================================================================================
    // shared rules
    // =================================================================================================================================

    private async Task<AmmunitionRequirement> LoadAsync(Guid id, CancellationToken ct) =>
        Guard.Found(await data.FindRequirementAsync(id, ct).ConfigureAwait(false), "Ammunition requirement", id);

    private async Task<AmmunitionReconciliation> LoadReconciliationAsync(Guid id, CancellationToken ct) =>
        Guard.Found(await data.FindReconciliationAsync(id, ct).ConfigureAwait(false), "Reconciliation", id);

    private async Task<bool> HoldsAsync(Guid userId, string permission, Guid unitId, DateOnly today, CancellationToken ct)
    {
        var user = await identity.FindUserAsync(userId, ct).ConfigureAwait(false);
        if (user is null || user.IsSystem || user.StatusCode != UserStatuses.Active)
        {
            return false;
        }

        var ancestors = await organization.GetAncestorIdsAsync(unitId, ct).ConfigureAwait(false);
        var grants = await identity.GetGrantScopesAsync(userId, permission, today, ct).ConfigureAwait(false);
        return grants.Any(g => g.ScopeUnitId == unitId || (g.IncludeSubunits && ancestors.Contains(g.ScopeUnitId)));
    }

    private static void RequireDocuments(IReadOnlyList<AmmDocumentInput>? documents) =>
        Guard.Rule(documents is { Count: > 0 } && documents.All(d => !string.IsNullOrWhiteSpace(d.Title) && !string.IsNullOrWhiteSpace(d.Reference)),
            "amm.documents.required", "Attach at least one supporting document (its title and reference).");

    private static AmmunitionEntry NewEntry(string number, Guid accountId, string kind, int quantity, string authority, string? remarks, Guid user, DateTime now) =>
        new() { EntryNumber = number, AccountId = accountId, KindCode = kind, Quantity = quantity, AuthorityReference = authority, Remarks = remarks, RecordedAt = now, RecordedByUserId = user };

    private void AddDocuments(string owner, Guid ownerId, IReadOnlyList<AmmDocumentInput>? documents, Guid user, DateTime now)
    {
        foreach (var d in documents ?? [])
        {
            data.Add(new AmmunitionDocumentRef { OwnerKind = owner, OwnerId = ownerId, Title = d.Title.Trim(), Reference = d.Reference.Trim(), AddedAt = now, AddedByUserId = user });
        }
    }

    private void Log(Guid unitId, Guid? requirementId, Guid? accountId, Guid? reconciliationId, string action, string? from, string? to, Guid actor, string? detail) =>
        data.Add(new AmmunitionEvent
        {
            UnitId = unitId, RequirementId = requirementId, AccountId = accountId, ReconciliationId = reconciliationId, ActionCode = action, FromStatus = from, ToStatus = to, ActorUserId = actor, Detail = detail, At = clock.UtcNow,
        });
}
