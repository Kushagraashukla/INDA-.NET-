namespace Inventory.Domain.Modules.Reconciliation;

/// <summary>Stock verification session (table <c>rec_verification</c>, T52). Frozen once COMPLETED or CANCELLED.</summary>
public sealed class Verification
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string VerificationNumber { get; set; }

    public Guid UnitId { get; set; }

    public Guid? StoreId { get; set; }

    public Guid? VerificationTypeValueId { get; set; }

    public DateTime StartedAt { get; set; }

    public DateTime? CompletedAt { get; set; }

    public string StatusCode { get; set; } = VerificationStatuses.Open;

    public Guid RecordedByUserId { get; set; }

    public string? SourceReference { get; set; }

    public string? Remarks { get; set; }

    public long RowVersion { get; set; } = 1;
}

/// <summary>Board member of a verification (table <c>rec_verification_member</c>, T53).</summary>
public sealed class VerificationMember
{
    public Guid VerificationId { get; set; }

    public Guid PersonId { get; set; }

    public string? MemberRole { get; set; }
}

/// <summary>Book vs counted quantity (table <c>rec_count_line</c>, T54).</summary>
public sealed class CountLine
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid VerificationId { get; set; }

    public Guid ItemTypeId { get; set; }

    public Guid? SerializedItemId { get; set; }

    public Guid? LotId { get; set; }

    /// <summary>Ledger position when counting started.</summary>
    public int BookQuantity { get; set; }

    /// <summary>Ledger watermark of that snapshot.</summary>
    public long BookEntrySeq { get; set; }

    public int CountedQuantity { get; set; }

    public string? Remarks { get; set; }

    public int Difference => CountedQuantity - BookQuantity;
}

/// <summary>Discrepancy and its resolution (table <c>rec_discrepancy</c>, T55). Flags an issue; never determines guilt.</summary>
public sealed class Discrepancy
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string DiscrepancyNumber { get; set; }

    public required string DiscrepancyTypeCode { get; set; }

    public Guid UnitId { get; set; }

    public Guid? StoreId { get; set; }

    public Guid ItemTypeId { get; set; }

    public Guid? SerializedItemId { get; set; }

    public Guid? LotId { get; set; }

    /// <summary>Signed: negative = short, positive = excess.</summary>
    public int QuantityDifference { get; set; }

    public required string SourceCode { get; set; }

    public Guid? SourceCountLineId { get; set; }

    public Guid? SourceDocumentLineId { get; set; }

    public Guid? ResponsiblePersonId { get; set; }

    public Guid? PersonnelFlagId { get; set; }

    public DateTime DetectedAt { get; set; }

    public string StatusCode { get; set; } = DiscrepancyStatuses.Open;

    public string? ResolutionCode { get; set; }

    public string? ResolutionRemarks { get; set; }

    public Guid? ResolutionDocumentId { get; set; }

    public Guid? ApprovalRequestId { get; set; }

    public DateTime? ResolvedAt { get; set; }

    public Guid RecordedByUserId { get; set; }

    public long RowVersion { get; set; } = 1;

    public bool IsFinal => StatusCode is DiscrepancyStatuses.Resolved or DiscrepancyStatuses.Cancelled;
}

/// <summary>Append-only investigation note (table <c>rec_discrepancy_note</c>, T56).</summary>
public sealed class DiscrepancyNote
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid DiscrepancyId { get; set; }

    public DateTime NotedAt { get; set; }

    public required string NoteText { get; set; }

    public Guid RecordedByUserId { get; set; }
}

public static class VerificationStatuses
{
    public const string Open = "OPEN";
    public const string Completed = "COMPLETED";
    public const string Cancelled = "CANCELLED";

    public static IReadOnlyList<string> All { get; } = [Open, Completed, Cancelled];
}

public static class DiscrepancyTypes
{
    public const string MissingItem = "MISSING_ITEM";
    public const string QuantityShort = "QUANTITY_SHORT";
    public const string QuantityExcess = "QUANTITY_EXCESS";
    public const string CasesShort = "CASES_SHORT";
    public const string IdentifierMismatch = "IDENTIFIER_MISMATCH";
    public const string Other = "OTHER";

    public static IReadOnlyList<string> All { get; } = [MissingItem, QuantityShort, QuantityExcess, CasesShort, IdentifierMismatch, Other];
}

public static class DiscrepancySources
{
    public const string Verification = "VERIFICATION";
    public const string DutyReturn = "DUTY_RETURN";
    public const string Other = "OTHER";

    public static IReadOnlyList<string> All { get; } = [Verification, DutyReturn, Other];
}

public static class DiscrepancyStatuses
{
    public const string Open = "OPEN";
    public const string UnderInvestigation = "UNDER_INVESTIGATION";
    public const string PendingApproval = "PENDING_APPROVAL";
    public const string Resolved = "RESOLVED";
    public const string Cancelled = "CANCELLED";

    public static IReadOnlyList<string> All { get; } = [Open, UnderInvestigation, PendingApproval, Resolved, Cancelled];
}

public static class DiscrepancyResolutions
{
    public const string Recovered = "RECOVERED";
    public const string Adjusted = "ADJUSTED";
    public const string WrittenOff = "WRITTEN_OFF";
    public const string Explained = "EXPLAINED";

    public static IReadOnlyList<string> All { get; } = [Recovered, Adjusted, WrittenOff, Explained];

    /// <summary>Resolutions that must reference a ledger document.</summary>
    public static bool NeedsDocument(string code) => code is Adjusted or WrittenOff;
}
