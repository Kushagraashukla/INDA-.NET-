namespace Inventory.Domain.Modules.Transactions;

/// <summary>Line of a transaction document (table <c>trx_document_line</c>, T34). Editable only while the document is DRAFT.</summary>
public sealed class DocumentLine
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid DocumentId { get; set; }

    public int LineNo { get; set; }

    public Guid ItemTypeId { get; set; }

    public Guid? SerializedItemId { get; set; }

    public Guid? LotId { get; set; }

    public int Quantity { get; set; }

    /// <summary>Individual concerned (drawn by / issued to / returned by).</summary>
    public Guid? PersonId { get; set; }

    public Guid? TeamId { get; set; }

    /// <summary>RETURN→ISSUE, DUTY_IN→DUTY_OUT, MAINTENANCE_IN→MAINTENANCE_OUT, REVERSAL→original line.</summary>
    public Guid? RelatedLineId { get; set; }

    public int? QuantityReturned { get; set; }

    public int? QuantityExpended { get; set; }

    public int? CasesDeposited { get; set; }

    /// <summary>Lookup list <c>RETURN_CONDITION</c>.</summary>
    public Guid? ReturnConditionValueId { get; set; }

    /// <summary>Defect description etc.</summary>
    public string? LineRemarks { get; set; }

    public long RowVersion { get; set; } = 1;
}
