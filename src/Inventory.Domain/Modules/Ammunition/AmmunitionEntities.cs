namespace Inventory.Domain.Modules.Ammunition;

/// <summary>
/// Ammunition Accounts: administrative accounting and record keeping only. These records are kept apart from the arms ledger (they never
/// reference a document line, stock balance or serialised item), so an ammunition balance can never merge with an arms balance.
/// The handling, storage, security and safety of ammunition stay with the official publications and orders.
/// </summary>
public static class AmmunitionEntryKinds
{
    public const string Receipt = "RECEIPT";
    public const string Issue = "ISSUE";
    public const string Expenditure = "EXPENDITURE";
    public const string Return = "RETURN";
    public const string TransferOut = "TRANSFER_OUT";
    public const string TransferIn = "TRANSFER_IN";

    public static IReadOnlyList<string> All { get; } = [Receipt, Issue, Expenditure, Return, TransferOut, TransferIn];

    /// <summary>Entries that put rounds back into (or on) the account; the others take rounds out of the account's balance. Expenditure does not touch the balance: the rounds left it at issue.</summary>
    public static int Effect(string kind) => kind switch
    {
        Receipt or Return or TransferIn => 1,
        Issue or TransferOut => -1,
        _ => 0,
    };
}

/// <summary>The six prescribed stages, as the persisted state of one requirement. The reconciliation is a separate record (stage 6).</summary>
public static class AmmunitionRequirementStatuses
{
    public const string Submitted = "SUBMITTED";
    public const string Returned = "RETURNED";
    public const string Approved = "APPROVED";
    public const string Issued = "ISSUED";
    public const string Acknowledged = "ACKNOWLEDGED";
    public const string Accounted = "ACCOUNTED";
    public const string Reconciled = "RECONCILED";
    public const string Cancelled = "CANCELLED";

    public static IReadOnlyList<string> All { get; } = [Submitted, Returned, Approved, Issued, Acknowledged, Accounted, Reconciled, Cancelled];
}

public static class AmmunitionReconciliationStatuses
{
    /// <summary>The custodian has declared the account's closing balance; the Quartermaster has not compared it yet.</summary>
    public const string Declared = "DECLARED";

    /// <summary>Compared with no difference; waits for the independent check.</summary>
    public const string Matched = "MATCHED";

    /// <summary>A difference was found: W7 was raised at that moment and this reconciliation cannot be completed.</summary>
    public const string Escalated = "ESCALATED";

    public const string Completed = "COMPLETED";

    public static IReadOnlyList<string> All { get; } = [Declared, Matched, Escalated, Completed];
}

public static class AmmunitionDocumentOwners
{
    public const string Requirement = "REQUIREMENT";
    public const string Issue = "ISSUE";
    public const string Acknowledgement = "ACKNOWLEDGEMENT";
    public const string PostActivity = "POST_ACTIVITY";
    public const string Receipt = "RECEIPT";
    public const string Transfer = "TRANSFER";
    public const string Reconciliation = "RECONCILIATION";

    public static IReadOnlyList<string> All { get; } = [Requirement, Issue, Acknowledgement, PostActivity, Receipt, Transfer, Reconciliation];
}

/// <summary>An ammunition account (<c>amm_account</c>): one ammunition type (and optional lot reference) of one unit. The balance is never stored: it is the sum of the entries.</summary>
public sealed class AmmunitionAccount
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string AccountNumber { get; set; }

    public Guid UnitId { get; set; }

    public Guid ItemTypeId { get; set; }

    /// <summary>Lot / batch reference as written on the issue documents; empty when the account is not kept by lot. Format not prescribed here.</summary>
    public string LotReference { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; }

    public Guid CreatedByUserId { get; set; }

    public long RowVersion { get; set; } = 1;
}

/// <summary>A training authority's requirement for rounds, with the expenditure authority (<c>amm_requirement</c>), carried through the six stages.</summary>
public sealed class AmmunitionRequirement
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string RequirementNumber { get; set; }

    public Guid UnitId { get; set; }

    public Guid ItemTypeId { get; set; }

    public int Quantity { get; set; }

    public required string Purpose { get; set; }

    public DateOnly ActivityDate { get; set; }

    /// <summary>The expenditure authority (order / sanction) that allows the rounds to be used. Required.</summary>
    public required string AuthorityReference { get; set; }

    public string StatusCode { get; set; } = AmmunitionRequirementStatuses.Submitted;

    public Guid SubmittedByUserId { get; set; }

    public DateTime SubmittedAt { get; set; }

    public int SubmissionCount { get; set; } = 1;

    /// <summary>The receiving authority the training authority names; only this person can acknowledge the issue.</summary>
    public Guid ReceivingAuthorityUserId { get; set; }

    /// <summary>Last decision remarks from the Company Commander (the reason when the requirement is returned).</summary>
    public string? DecisionRemarks { get; set; }

    public Guid? AccountId { get; set; }

    public Guid? ReconciliationId { get; set; }

    public DateTime? CompletedAt { get; set; }

    public long RowVersion { get; set; } = 1;
}

/// <summary>The Company Commander's sub-unit accountability sign-off (<c>amm_approval</c>): one row per decision, never edited.</summary>
public sealed class AmmunitionApproval
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid RequirementId { get; set; }

    /// <summary>APPROVED or RETURNED.</summary>
    public required string DecisionCode { get; set; }

    public Guid DecidedByUserId { get; set; }

    public DateTime DecidedAt { get; set; }

    public string? Remarks { get; set; }

    /// <summary>The requirement's authority reference as it stood at the decision.</summary>
    public required string AuthorityReference { get; set; }

    public int SubmissionNo { get; set; }
}

/// <summary>
/// A ledger line of an account (<c>amm_entry</c>). Append-only (database trigger): history is corrected only by a new entry, never by editing an old one.
/// <see cref="Quantity"/> is always positive; <see cref="AmmunitionEntryKinds.Effect"/> says whether it adds to or takes from the balance.
/// </summary>
public sealed class AmmunitionEntry
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string EntryNumber { get; set; }

    public Guid AccountId { get; set; }

    public required string KindCode { get; set; }

    public int Quantity { get; set; }

    public Guid? RequirementId { get; set; }

    /// <summary>The issue entry an expenditure or return belongs to.</summary>
    public Guid? IssueEntryId { get; set; }

    /// <summary>Shared by the two sides of a transfer.</summary>
    public string? TransferReference { get; set; }

    /// <summary>Order, voucher or other reference the entry is made under (receipt voucher, transfer order, expenditure authority).</summary>
    public required string AuthorityReference { get; set; }

    public string? Remarks { get; set; }

    public DateTime RecordedAt { get; set; }

    public Guid RecordedByUserId { get; set; }
}

/// <summary>The receiving authority's acknowledgement of one issue entry (<c>amm_acknowledgement</c>).</summary>
public sealed class AmmunitionAcknowledgement
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid RequirementId { get; set; }

    public Guid IssueEntryId { get; set; }

    public Guid AcknowledgedByUserId { get; set; }

    public DateTime AcknowledgedAt { get; set; }

    public int QuantityReceived { get; set; }

    public string? Remarks { get; set; }
}

/// <summary>A supporting document reference attached to a record (<c>amm_document_ref</c>): what it is and where it can be found. The file itself is not stored here.</summary>
public sealed class AmmunitionDocumentRef
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string OwnerKind { get; set; }

    public Guid OwnerId { get; set; }

    public required string Title { get; set; }

    public required string Reference { get; set; }

    public DateTime AddedAt { get; set; }

    public Guid AddedByUserId { get; set; }
}

/// <summary>
/// Reconciliation of one account for a period (<c>amm_reconciliation</c>): the custodian's declared balance, the Quartermaster's comparison with the books and
/// the independent check. A difference raises a W7 discrepancy (<see cref="DiscrepancyId"/>) the moment the comparison is recorded.
/// </summary>
public sealed class AmmunitionReconciliation
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string ReconciliationNumber { get; set; }

    public Guid AccountId { get; set; }

    public Guid UnitId { get; set; }

    public DateOnly PeriodFrom { get; set; }

    public DateOnly PeriodTo { get; set; }

    public string StatusCode { get; set; } = AmmunitionReconciliationStatuses.Declared;

    public Guid CustodianUserId { get; set; }

    public int DeclaredBalance { get; set; }

    public string? DeclaredRemarks { get; set; }

    public DateTime DeclaredAt { get; set; }

    public Guid? QuartermasterUserId { get; set; }

    /// <summary>The balance the entries gave when the Quartermaster compared (frozen on the record).</summary>
    public int? BookBalance { get; set; }

    /// <summary>Rounds issued for the period's requirements that neither expenditure nor return explains (frozen).</summary>
    public int? UnaccountedRounds { get; set; }

    /// <summary>Declared balance minus book balance.</summary>
    public int? BalanceDifference { get; set; }

    public string? ComparisonRemarks { get; set; }

    public DateTime? ComparedAt { get; set; }

    public Guid? DiscrepancyId { get; set; }

    public DateTime? CompletedAt { get; set; }

    public long RowVersion { get; set; } = 1;
}

/// <summary>The independent check of a matched reconciliation by a designated authority other than the Quartermaster and the custodian (<c>amm_independent_check</c>).</summary>
public sealed class AmmunitionIndependentCheck
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid ReconciliationId { get; set; }

    public Guid CheckedByUserId { get; set; }

    public DateTime CheckedAt { get; set; }

    public int CheckedBalance { get; set; }

    public string? Remarks { get; set; }
}

/// <summary>Append-only workflow and audit history of the module (<c>amm_event</c>).</summary>
public sealed class AmmunitionEvent
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid UnitId { get; set; }

    public Guid? RequirementId { get; set; }

    public Guid? AccountId { get; set; }

    public Guid? ReconciliationId { get; set; }

    public required string ActionCode { get; set; }

    public string? FromStatus { get; set; }

    public string? ToStatus { get; set; }

    public Guid ActorUserId { get; set; }

    public string? Detail { get; set; }

    public DateTime At { get; set; }
}
