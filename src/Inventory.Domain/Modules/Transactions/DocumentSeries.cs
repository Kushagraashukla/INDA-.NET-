namespace Inventory.Domain.Modules.Transactions;

/// <summary>Document numbering counter per unit, kind and year (table <c>trx_document_series</c>, T32).</summary>
public sealed class DocumentSeries
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid UnitId { get; set; }

    public required string DocumentKindCode { get; set; }

    public int CalendarYear { get; set; }

    public required string Prefix { get; set; }

    public long LastNumber { get; set; }

    public long RowVersion { get; set; } = 1;
}
