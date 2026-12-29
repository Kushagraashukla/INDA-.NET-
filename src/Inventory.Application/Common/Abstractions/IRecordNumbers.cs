namespace Inventory.Application.Common.Abstractions;

/// <summary>
/// Human-readable numbers for records numbered outside <c>trx_document_series</c> (assignments
/// follow their issue document). Format <c>PREFIX/YYYY/NNNNN</c>, counted per prefix and year; the
/// caller runs inside a write transaction and the column's unique index rejects any duplicate.
/// </summary>
public interface IRecordNumbers
{
    Task<string> NextAsync(RecordSeries series, int year, CancellationToken cancellationToken);
}

public enum RecordSeries
{
    Inspection,
    Defect,
    MaintenanceCase,
    Verification,
    Discrepancy,
    Demand,
    Condemnation,
    TrainingFiring,
    LossReport,
    Handover,
    PrivateArm,
    ReviewAction,
    Board,

    /// <summary><c>EWR-yyyy-nnnn</c> (registration of existing weapons).</summary>
    WeaponRegistration,

    /// <summary><c>DEM-yyyy-nnnn</c> (permanent-issue demands).</summary>
    PermanentDemand,

    /// <summary><c>IO-yyyy-nnnn</c>.</summary>
    IssueOrder,

    /// <summary><c>ISV-yyyy-nnnn</c>.</summary>
    IssueVoucher,

    /// <summary><c>IND-yyyy-nnnn</c> (W2 duty indents).</summary>
    DutyIndent,

    /// <summary><c>RET-yyyy-nnnn</c> (W3 return requests).</summary>
    ReturnRequest,

    /// <summary><c>TRF-yyyy-nnnn</c> (W6 transfer requests).</summary>
    TransferRequest,
    RepairDemand,
    /// <summary><c>ERC-yyyy-nnnn</c> (Workflow 5 expected receipts).</summary>
    ExpectedReceipt,
}
