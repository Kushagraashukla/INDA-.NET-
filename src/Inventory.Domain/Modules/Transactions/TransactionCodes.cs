namespace Inventory.Domain.Modules.Transactions;

/// <summary>The 16 fixed document kinds (DATABASE_DESIGN §4.6, PD-02).</summary>
public static class DocumentKinds
{
    public const string OpeningBalance = "OPENING_BALANCE";
    public const string Receipt = "RECEIPT";
    public const string Transfer = "TRANSFER";
    public const string OwnershipTransfer = "OWNERSHIP_TRANSFER";
    public const string CustodyChange = "CUSTODY_CHANGE";
    public const string Issue = "ISSUE";
    public const string Return = "RETURN";
    public const string DutyOut = "DUTY_OUT";
    public const string DutyIn = "DUTY_IN";
    public const string MaintenanceOut = "MAINTENANCE_OUT";
    public const string MaintenanceIn = "MAINTENANCE_IN";
    public const string AdjustmentIncrease = "ADJUSTMENT_INCREASE";
    public const string AdjustmentDecrease = "ADJUSTMENT_DECREASE";
    public const string WriteOff = "WRITE_OFF";
    public const string Reversal = "REVERSAL";
    public const string IdentifierCorrection = "IDENTIFIER_CORRECTION";

    public static IReadOnlyList<string> All { get; } =
    [
        OpeningBalance, Receipt, Transfer, OwnershipTransfer, CustodyChange, Issue, Return, DutyOut, DutyIn,
        MaintenanceOut, MaintenanceIn, AdjustmentIncrease, AdjustmentDecrease, WriteOff, Reversal, IdentifierCorrection,
    ];

    /// <summary>Approval action code of a kind (<c>TRX.&lt;kind&gt;</c>, §4.8).</summary>
    public static string ActionCode(string kind) => "TRX." + kind;

    /// <summary>Kinds whose lines must reference an earlier line (<c>related_line_id</c>) and that kind.</summary>
    public static string? RelatedKind(string kind) => kind switch
    {
        Return => Issue,
        DutyIn => DutyOut,
        MaintenanceIn => MaintenanceOut,
        _ => null,
    };
}

/// <summary>Codes allowed in <c>trx_document.status_code</c>.</summary>
public static class DocumentStatuses
{
    public const string Draft = "DRAFT";
    public const string Submitted = "SUBMITTED";
    public const string Approved = "APPROVED";
    public const string Rejected = "REJECTED";
    public const string Posted = "POSTED";
    public const string Cancelled = "CANCELLED";

    public static IReadOnlyList<string> All { get; } = [Draft, Submitted, Approved, Rejected, Posted, Cancelled];
}

/// <summary>Codes allowed in <c>trx_accounting_period.status_code</c>.</summary>
public static class PeriodStatuses
{
    public const string Open = "OPEN";
    public const string Closed = "CLOSED";

    public static IReadOnlyList<string> All { get; } = [Open, Closed];
}
