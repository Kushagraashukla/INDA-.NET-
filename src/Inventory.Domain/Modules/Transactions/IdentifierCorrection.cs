namespace Inventory.Domain.Modules.Transactions;

/// <summary>Identifier correction on an IDENTIFIER_CORRECTION document (table <c>trx_identifier_correction</c>, T35).</summary>
public sealed class IdentifierCorrection
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid DocumentId { get; set; }

    public Guid SerializedItemId { get; set; }

    /// <summary>Null = the primary serial number.</summary>
    public Guid? IdentifierTypeValueId { get; set; }

    public required string OldValue { get; set; }

    public required string NewValue { get; set; }
}
